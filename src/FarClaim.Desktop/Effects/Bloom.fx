// DesktopGL separable five-tap filter. SpriteBatch provides the stock vertex shader.
sampler2D Emission : register(s0);
float2 StepSize;

float4 BlurPixel(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float3 colour = tex2D(Emission, uv - 2 * StepSize).rgb * 0.0625
                  + tex2D(Emission, uv - StepSize).rgb * 0.25
                  + tex2D(Emission, uv).rgb * 0.375
                  + tex2D(Emission, uv + StepSize).rgb * 0.25
                  + tex2D(Emission, uv + 2 * StepSize).rgb * 0.0625;
    return float4(colour * tint.rgb, 0);
}

technique EmissiveBlur
{
    pass Blur
    {
        PixelShader = compile ps_3_0 BlurPixel();
    }
}
