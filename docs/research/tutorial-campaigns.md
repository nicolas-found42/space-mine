# Learning the campaign in the first save

Research date 18 December 2026. Far Claim baseline `03c1fee`. These are first-party descriptions and mission definitions, with design proposals below. No gameplay or participant outcomes were measured.

**Recommendation.** Give the pilot a paying job in their own ship. Let them switch off the prompts at any point. The campaign should still recognize the ore they collect, the sale they make and the first order they give.

## First-party examples

### Endless Sky — a passenger who teaches on the job

On the default start, James offers tips on a passenger trip from New Boston to New Greenland. Completion pays 10,000 credits. The [opening mission](<https://github.com/endless-sky/endless-sky/blob/5ce50d2f8aa9b900c47de947e6695195b267fa48/data/human/intro%20missions.txt#L577-L603>) puts the lesson inside a commercial transaction.

The [family transport follow-up](<https://github.com/endless-sky/endless-sky/blob/5ce50d2f8aa9b900c47de947e6695195b267fa48/data/human/intro%20missions.txt#L607-L635>) checks completion of the first job and the player's ship categories. The pilot can decline. When capacity is short, James names the shortfall and suggests cancelling another job or returning later. This is a local way out of one blocked offer. The script alone does not establish a global tutorial switch.

### Naev — separate skipping, diagnosis and recovery

The [ship AI](<https://github.com/naev/naev/blob/1e5a41ee629ea76bc04daac00c742dca55e4af94/dat/missions/tutorial/tutorial.lua#L101-L137>) distinguishes skipping the flight introduction from silencing all hints. The first choice preserves later prompts and warns that replaying the introduction requires a new game. In a [ship recovery job](<https://github.com/naev/naev/blob/1e5a41ee629ea76bc04daac00c742dca55e4af94/dat/missions/tutorial/nelly02.lua#L145-L202>), Nelly checks whether a disabling weapon is fitted, owned but unfitted, or absent. Only the last case calls for buying one.

The [mining job](<https://github.com/naev/naev/blob/1e5a41ee629ea76bc04daac00c742dca55e4af94/dat/missions/tutorial/nelly03.lua#L269-L290>) starts drilling when distance and relative speed are both low. In the [timing exercise](<https://github.com/naev/naev/blob/1e5a41ee629ea76bc04daac00c742dca55e4af94/dat/missions/tutorial/nelly03.lua#L199-L241>), a miss prompts another try. After more than three unsuccessful attempts the pilot can retry or take the return trip. [Back at the destination](<https://github.com/naev/naev/blob/1e5a41ee629ea76bc04daac00c742dca55e4af94/dat/missions/tutorial/nelly03.lua#L293-L319>), the mission pays and Nelly suggests selling surplus cargo if any was added. The useful distinction is between getting into position and perfecting the timing.

### EVE Online — one tracked goal, credit for detours

[CCP's mining chapter diary](<https://www.eveonline.com/news/view/npe-update-teach-a-man-to-fish>) describes splitting long station stops into shorter visits tied to the next task, including fitting a ship for the job ahead. Mining leads to selling the proceeds for ISK, reading the wallet and finding further work in the Agency's resource tab. The [20.03 patch notes](<https://www.eveonline.com/news/view/patch-notes-version-20-03>) confirm the chapter shipped. This is historical evidence about that introduction.

The Industrialist path includes mining and trading. Aura highlights suggested goals. Selecting one reveals risk, reward and hints. In the documented version, only one goal was actively tracked, but work on other goals still counted. Switching goals preserves progress. [CCP's AIR Career Program guide](<https://support.eveonline.com/hc/en-us/articles/5194673685148-AIR-Career-Program>) describes career selection and tracking. This is evidence about ongoing progression, separate from any initial flight lesson.

### Distant Worlds 2 — bring help back where the question arises

The [manual, Interface Tours and Tutorials](<https://ftp.matrixgames.com/pub/DistantWorlds2/DW2%20Manual%20EBOOK.pdf#page=12>) describes tours that start automatically with a new game and can be re-enabled through **Game Menu → Tours**. Under [The Basic User Interface, p. 29](<https://ftp.matrixgames.com/pub/DistantWorlds2/DW2%20Manual%20EBOOK.pdf#page=29>), it also describes question-mark buttons for tours of individual menus and screens. A returning player can revisit one unfamiliar panel.

[Advisors and Automation, p. 34](<https://ftp.matrixgames.com/pub/DistantWorlds2/DW2%20Manual%20EBOOK.pdf#page=34>) gives each area a choice of manual control, suggestions requiring approval, suggestions that execute unless vetoed, or automation. The [first developer diary](<https://www.matrixgames.com/news/distant-worlds-2-dev-diary-1>) describes how most ignored messages expire into a log. These features address two different problems. The player can choose who acts and can recover information missed while busy.

### Stellaris Console Edition — explain what a survey enables

[Paradox's introductory guide](<https://news.xbox.com/en-us/2019/03/01/tips-and-tricks-for-stellaris-console-edition/>) explains that surveying with a science ship reveals mineable resources and habitable worlds. Its [console 2.2 guide](<https://news.xbox.com/en-us/2020/05/29/survive-and-thrive-stellaris-console-edition/>) follows exploration with construction ships building outposts and colony ships settling viable planets. It distinguishes capacity limits that carry economic penalties from prohibitions and suggests market purchases for shortages. These are published lessons for those versions. They establish neither a scripted in-game sequence nor the current controller layout.

## Proposed Far Claim sequence

Use the normal expedition slot, starting ship and economy. The [first sale](../index.md#make-your-first-sale) and [first crew order](../crew.md) at `03c1fee` supply the milestones. The prompts, recovery rules and skip behavior below are proposals.

| Moment | What to show on the controller | When to move on or help |
| --- | --- | --- |
| First approach | Show the bound survey action, then point to the selected seam. Explain steering and braking as the distance closes. | If the pilot overshoots, keep the seam marked and show how to brake and turn back. Accept an approach made before the prompt. |
| First cut | At cutting range show the cutter binding. When a piece breaks free, move the marker to the piece and show hold tonnage. | If the beam crosses a gap, point to solid rock. If pieces are loose but the hold is empty, teach slow pickup. Count cargo aboard separately from rock broken. |
| First sale | Show the remaining amount toward 12 t, then the Wake Exchange ring. Show approach speed and the dock action. Give **Sell Hold** its own confirmation. | Explain a rejected approach with the unmet condition. After sale show the credit change and **Cash at the Wake**. A held dock button must never confirm a sale. |
| First delegation | Introduce the yard when the pilot can make a buying decision. Show the cost of the miner, hiring and payday. Then focus the new hull and its **Mine** order. | If the ship already exists, inspect crew and orders before recommending another purchase. Distinguish a draft, a transmitted order and the first delivery receipt. For a stalled order show the actual obstacle and its remedy. |
| First independent decision | Use the receipt's port and tonnage to ask where the next load should go. Offer supply or expansion guidance when the pilot selects that destination. | Use the first receipt to introduce the refinery. Let the player choose when to adjust orders or inspect the wider campaign. |

**After the first receipt.** Keep the main goals moving through supply, defense and ratification. Let the pilot track specialist work on demand. When a receiver is selected, compare [selling for credits with delivering to a depot](../learn.md#exchange-and-depot). When the pilot places a relay, identify its fuel source and show which claims lose connection if it goes dark. On a broken route, focus the affected link in the Atlas. At [ratification](../learn.md#claims-and-ratification), show the unmet condition for the chosen charter and a route to address it. Teach each decision when the player can act on it.

**Skip and resume.** Offer **Start Guided Campaign** and **Skip Tutorial** at launch. Let the player change guidance from pause. Preserve the same ship, funds, orders and save. Rebuild the next prompt from completed milestones and present conditions on load. A previous sale still counts with an empty hold. Keep one prompt visible and make older advice available in the relevant panel. Resolve glyphs from active bindings and return focus to the previous control after closing help.

**Acceptance to run.** Start a fresh slot with a remapped pad and reach the first receipt without keyboard input. Repeat with guidance off. Detour before the sale, reload after it and resume with an order already transmitted. Check that neither skipping nor resuming creates cargo, pays twice, issues orders or forces a repeated sale. Test first-time discovery separately with a fresh participant under the [playtesting procedure](../playtesting.md).

## Verification

Keenable and TinyFish retrieved primary material. The script links pin the inspected revisions. Jev verified 23 material external claims against public excerpts at its automatic acceptance threshold. One inference about a Naev prerequisite remained uncertain and is excluded. The sources do not establish how well new players learn these systems or whether the proposed controller flow works in Far Claim.
