# Mirthwood: Echoes daily work and shop hours

Steam 1.2.8 and 1.2.9 single-player only. The schedule has its own assembly check. Other interaction hooks keep their existing compatibility rules. The [roster](../module/WorkRoster.cs) gives 60 existing residents 74 shift definitions. Job assignments and opening times are design choices based on nearby workplaces, native occupations and settlement groups. They establish neither ownership nor recorded attendance. No new actors, succession records or save keys are created.

## At the shop

Thirteen fixed counters have schedules. Ordinary shops trade 09:00–17:00, inns 12:00–22:00 and Thieves’ End 12:00–18:00. Greyshore has Annora from 09:00 and Anne from 14:00, with an hour of overlap. Special vendors, the conditional Black Market and event merchants retain native access. Morwen’s counter and the Brightoak smithy must be active before dispatch.

Brightoak’s seed stall has one scheduled seller each day, 09:00–17:00. Kimberley works the first three days of each seven-day cycle and Averil the next four. The cycle starts on native day zero and continues across season and year changes. The other seller follows native routines. Lateness, absence or an uncertain identity never calls in the other seller. Without the scheduled seller at her post, the register stays unavailable. Town listings show only that day’s shift.

The native Trade option shows hours and current coverage below its action text. Opening and submitting require an eligible attendant within 0.4 world units of their individual counter post, on the same floor, with standing space and a clear line above the counter edge. Mobile workers must have arrived on their ordinary tree with no outstanding path. Clifford and Clayton can serve from their stationary placements without enabling movement. A missing worker, ambiguous identity, late relief or interruption can leave a counter unattended. The session watcher checks every 0.2 real seconds. The game retains inventory, pricing and settlement.

Clayton and Anastasia can also serve while facing and working at their own loaded anvil during opening hours. The shared character rig has no distinct smithing clip. Echoes uses an active downward tool stroke (`actionMine`) within 2.1 units, at the side of the exact station, as a visual cue. Standing nearby is insufficient. Echoes never triggers mining or enables a station. Neither smith has an authored work route, so the ordinary counter post remains the fallback. Check whether the motion actually occurs in play.

## Work and evenings

The [schedule](../module/ResidentSchedule.cs) joins the native ordinary selector. Most commutes begin up to 20 game minutes before work. For the 09:00 Brightoak seed opening, Averil can set out at 07:00 and Kimberley at 07:30 on their respective workdays. Averil's longer allowance accounts for observed delays during morning conversations. Starting one hour before departure and through service, the seller skips new leisure trips and defers ordinary resident-to-resident chats. A reciprocal ambient exchange can finish at the next response boundary through native cleanup. Player Talk and invited groups retain priority. From departure through service a safe seller can give up a matching leisure walk and its reserved spot when the stall is active. Existing animations, sleep, meals and conversations can still delay arrival. The other seller keeps the ordinary day off. Workers walk to sampled points. Away from tills they make small local movements. Clerks hold their post and use native horizontal facing toward the register or the west customer approach at the seed stall. Talk can turn them. The scaled walk timeout is 90 seconds for the seed post and 60 seconds elsewhere. Three failed rounds of position checks lead to a 60-second cooldown before retry at a decision boundary. No teleport is requested. Resource workers such as Oscar and Dobbin return to the native work selector at their post. Stock work can choose a nearby resource or continue past a boundary. Counter duty suppresses discretionary native work.

Inn staff and Brightoak general-store clerks give the counter one extra lookup after five scaled seconds when a shift loads without an active register. If it remains unavailable they can resume ordinary activities. Once the counter is active, a safe clerk in the commute window or on duty skips new leisure reservations and can hand over a matching walk to a relaxation spot. A clerk already reading can finish early through the native relaxation sequence, which stops the reading animation and releases the spot. This requires the matching reading pose and excludes live conversations, group gatherings, protected activities and disabled controllers. Other animations can still delay arrival. Service requires actual attendance throughout.

### Tavern service and table rounds

Both workers are scheduled from 12:00 to 22:00. They can set out from 10:00 once any earlier shift ends. Helen finishes baking at 11:00. Meriel and Petra finish gathering herbs at 10:00, and Pascal leaves the woodlot at 09:00.

| Inn | Register | Tables and register cover |
|---|---|---|
| Bog & Briar | Clifford | Meriel |
| Hazy Hag | Lena | Nicolas |
| Crossroads Inn | Boggo | Helen |
| Greyshore inn | Joan | Pascal |
| Ashmire Inn | Ivar | Petra |

Either worker can serve at their own post. A lone worker stays at the till. A [table round](../module/TavernCleaning.cs) can start only after both workers qualify there. The second worker can walk directly to another free table after wiping the first, with fresh checks for safe access and a route back. A round visits at most two different tables. No new table starts in the final 15 game minutes. After returning, the worker pauses at the register before another round.

The cleaner cannot serve while away. Losing the other worker, a blocked register, a conversation, an open Trade menu, danger, a quest or a change of shift or scene interrupts cleaning. The cleaner walks back when eligible. If neither worker qualifies, the till stays unattended. No remote sale fills that gap.

The [original wipe](../module/TavernWipe.cs) uses a short side-facing hand motion and a cosmetic cloth at an empty tabletop edge. The native adult East-West idle and petting reach inform the planted stance and hand travel. The cloth is a temporary visual prop. It changes no inventory, furniture or shared character skin. Check the projected contact, mirroring, sleeves, table overlap, grip and removal on interruption at each inn in a copied save. Verify both single-table and direct table-to-table rounds, blocked paths, missing cover, closing and reload. Authored approaches alone do not establish that a worker can reach a free edge.

### Alternative work positions

Every shift starts with its original work point. If that point is blocked or unreachable, the worker tries the [nearby positions](../module/WorkAlternates.cs) for that resident and shift start, in order. For example, a festival flowerpot can obstruct Farrah's usual position at the Brightoak general store. The [route checks](../module/FestivalPost.cs) require standing room, compatible floors, a clear approach at the workplace and a complete route for that worker. Seven outdoor shifts use a surveyed reference height for alternatives where the original marker differs from the nearby ground. A surveyed point can still be unavailable in a loaded scene.

The schedule tries one candidate at a time. A failed round covers the original and all its alternatives. An accepted position stays selected for the shift while it remains usable. A newly blocked counter immediately stops serving. A second obstruction check allows passing residents to clear before the worker chooses again. The clerk must reach the selected post and still meet the same 0.4-unit limit. Opening Trade and submitting an exchange both recheck that post and the clerk's feet. Stationary controllers are never enabled or moved. The separate anvil rule still requires actual work at the matching anvil.

Away from shops, residents use the selected place for short local movements. Resource workers resume the native work selector once they reach a clear work area. Alternative positions never change the roster, hours or assigned workplace.

### Meals and leisure

Meals are assumed to happen at work. Echoes schedules no meal break and plays no eating action. During the commute window and shift, hunger starts no new trip home or to an inn. Echoes leaves food, inventory and hunger values unchanged. Native meals resume off duty, including between distinct jobs. Energy drain above 60 during native sleep hours still releases a tired resident for rest. Talk pauses steering. Combat, events and special trees retain native priority.

Outside duty, native meals, rest, conversation and random relaxation supply variation. An identified inn marker requires current service and another 45 minutes of posted coverage at reservation. Native capacity applies per marker. Arrival checks room and staff again. Refusal releases the place and fails that branch. Home meals remain available. No extra seats, room-wide quota, forced nightly visit, mid-meal eviction or guaranteed homeward trip are added.

## Counter references and limitations

Steam 1.2.8 shop scenes provide the stand, table, anvil and wall positions. The register census, counter bounds and trade window hierarchy matched on 1.2.9. In the Brightoak seed stall trade window, check the top frame above the capital T and the hours below the title, including after a language change. The title sits nine UI units above its original center to clear the frame while leaving space for hours. Look behind the bars at Crossroads, Greyshore, Ashmire and both Brightoak inns. At the Brightoak seed stall with the neighboring farm loaded, the canopy hid the sellers at both east posts. Kimberley and Averil now have separate standing spots south of the table and stool, toward the camera. Check each seller’s head and torso from the west customer approach and side on her assigned days. Check the handover after sleep and reload. The roofed Brightoak general store and tented animal market also use southern posts, with a central customer lane. Verify both views there in play. Check the smithy after Hammer Time and Morwen’s table after Barren Rock Bandits. The standing spots use the staff side inferred from those objects, nearby authored work points and the positions of Clifford and Clayton. Paired workers have separate spots. Mobile clerks temporarily shorten their stopping distance while approaching. An obstructed post can leave a counter closed.

Floor and obstacle checks cannot prove visibility from the gameplay camera, especially beneath awnings. The native left/right cue cannot show a turn directly along the depth axis. Confirm the staff and customer lanes at the Greyshore stall, animal market, seed stall, Morwen’s table and Thieves’ End.

## Copied-save checks still required

Compare the native Trade parchment at the Brightoak seed stall and Crossroads inn with the expanded prompt. The localized action and hours use the native font, side padding and centered alignment. Long status lines move below the hours. Check the inset above and below, keyboard and controller icons, adjacent options, language changes and reuse for Speak. Check actual Harmony installation, walkable routes, doorways, floors, idle movement, stationary clerks, quest activation, paired shifts, paused sale invalidation and balances. Follow meals, sleep, reservation release, tool use, native chat, combat recovery and scene reload across two days. Check original save and backup hashes. Offline checks do not establish live compatibility.
