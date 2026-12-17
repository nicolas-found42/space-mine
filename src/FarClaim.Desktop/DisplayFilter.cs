using System.Buffers.Binary;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly string[] DisplayFilterNames = ["OFF", "GREYSCALE", "HIGH CONTRAST", "GREY + CONTRAST"];
    private Effect? displayFilter;
    private EffectParameter? displayFilterTone;
    private bool displayFilterChecked;

    private string DisplayFilterCaption => settings.DisplayFilter != 0 && displayFilterChecked && displayFilter is null
        ? "FILTER · UNAVAILABLE"
        : $"FILTER · {DisplayFilterNames[settings.DisplayFilter]}";

    private void CycleDisplayFilter()
    {
        settings.DisplayFilter = (settings.DisplayFilter + 1) % DisplayFilterNames.Length;
        SaveSettingsQuietly();
    }

    // Applied while the finished canvas is copied to the back buffer, so the HUD, decks and flight
    // field share one filter. Returns null (stock copy) when the filter is off or could not load.
    private Effect? PresentationFilter()
    {
        if (settings.DisplayFilter == 0) return null;
        if (!displayFilterChecked)
        {
            displayFilterChecked = true;
            displayFilter = DisplayFilterShader.TryCreate(GraphicsDevice);
            displayFilterTone = displayFilter?.Parameters["StepSize"];
        }
        if (displayFilter is null || displayFilterTone is null) return null;
        // x desaturates; y lowers the black point and lifts mid-tones so dim labels separate from panels.
        displayFilterTone.SetValue(new Vector2(settings.DisplayFilter is 1 or 3 ? 1 : 0, settings.DisplayFilter >= 2 ? 1 : 0));
        return displayFilter;
    }
}

// No effect compiler runs at build time, so this filter reuses the checked-in DesktopGL bloom container
// (Effects/Bloom.mgfxo). Its OpenGL pixel stage is GLSL text with a length prefix; the container already
// declares what SpriteBatch needs: one texture sampler (ps_s0), one float2 parameter (StepSize, read here
// as ps_uniforms_vec4[0].xy) and the stock sprite vertex shader's varyings. Only that GLSL and the effect
// cache key change. Readbacks in the helm probe verify the result on the running device.
internal static class DisplayFilterShader
{
    private const string Glsl = """
        #ifdef GL_ES
        precision mediump float;
        precision mediump int;
        #endif

        uniform vec4 ps_uniforms_vec4[1];
        uniform sampler2D ps_s0;
        varying vec4 vFrontColor;
        varying vec4 vTexCoord0;

        void main()
        {
        	vec4 tone = ps_uniforms_vec4[0];
        	vec4 source = texture2D(ps_s0, vTexCoord0.xy);
        	float luma = dot(source.rgb, vec3(0.2126, 0.7152, 0.0722));
        	vec3 colour = mix(source.rgb, vec3(luma), tone.x);
        	float black = 0.06 * tone.y;
        	colour = clamp((colour - black) / (1.0 - black), 0.0, 1.0);
        	colour = pow(colour, vec3(1.0 - 0.3 * tone.y));
        	gl_FragColor = vec4(colour, source.a) * vFrontColor;
        }

        """;

    public static Effect? TryCreate(GraphicsDevice device)
    {
        try
        {
            using var resource = typeof(DisplayFilterShader).Assembly.GetManifestResourceStream("FarClaim.Desktop.Effects.Bloom.mgfxo");
            if (resource is null)
            {
                Console.WriteLine("Display filter: unavailable (no DesktopGL effect container).");
                return null;
            }
            using var bytes = new MemoryStream();
            resource.CopyTo(bytes);
            var effect = new Effect(device, Patch(bytes.ToArray()));
            if (effect.Parameters["StepSize"] is null)
            {
                effect.Dispose();
                return null;
            }
            Console.WriteLine("Display filter: DesktopGL greyscale and contrast pass.");
            return effect;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or IOException)
        {
            Console.Error.WriteLine($"Display filter: unavailable ({error.Message}).");
            return null;
        }
    }

    public static byte[] Patch(byte[] container)
    {
        var marker = Encoding.ASCII.GetBytes("#ifdef GL_ES");
        var start = container.AsSpan().IndexOf(marker);
        if (start < 4) throw new InvalidOperationException("The effect container has no GLSL stage.");
        var length = BinaryPrimitives.ReadInt32LittleEndian(container.AsSpan(start - 4));
        if (length <= 0 || start + length > container.Length ||
            !Encoding.ASCII.GetString(container, start, length).Contains("void main()", StringComparison.Ordinal))
            throw new InvalidOperationException("The effect container's GLSL stage is not length-prefixed.");
        var glsl = Encoding.ASCII.GetBytes(Glsl.ReplaceLineEndings("\n"));
        var patched = new byte[container.Length - length + glsl.Length];
        container.AsSpan(0, start - 4).CopyTo(patched);
        BinaryPrimitives.WriteInt32LittleEndian(patched.AsSpan(start - 4), glsl.Length);
        glsl.CopyTo(patched, start);
        container.AsSpan(start + length).CopyTo(patched.AsSpan(start + glsl.Length));
        // MonoGame caches effects by this header key; a distinct key keeps the bloom blur from being reused.
        BinaryPrimitives.WriteInt32LittleEndian(patched.AsSpan(6), BinaryPrimitives.ReadInt32LittleEndian(container.AsSpan(6)) ^ 0x46494c54);
        return patched;
    }
}
