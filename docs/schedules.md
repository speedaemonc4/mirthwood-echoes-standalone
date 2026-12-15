# Mirthwood: Echoes daily work and shop hours

Steam 1.2.8 and 1.2.9 single-player only. The schedule has its own assembly check. Other interaction hooks keep their existing compatibility rules. The [roster](../module/WorkRoster.cs) gives 60 existing residents 72 daily blocks. Job assignments and opening times are design choices based on nearby workplaces, native occupations and settlement groups. They establish neither ownership nor recorded attendance. No new actors, succession records or save keys are created.

## At the shop

Thirteen fixed counters have schedules. Ordinary shops trade 09:00–17:00, inns 12:00–22:00 and Thieves’ End 12:00–18:00. Greyshore has Annora from 09:00 and Anne from 14:00, with an hour of overlap. Special vendors, the conditional Black Market and event merchants retain native access. Morwen’s counter and the Brightoak smithy must be active before dispatch.

The native Trade option shows hours and current coverage below its action text. Opening and submitting require an eligible attendant within 0.4 world units of their individual counter post, on the same floor, with standing space and a clear line above the counter edge. Mobile workers must have arrived on their ordinary tree with no outstanding path. Clifford and Clayton can serve from their stationary placements without enabling movement. A missing worker, ambiguous identity, late relief or interruption can leave a counter unattended. The session watcher checks every 0.2 real seconds. The game retains inventory, pricing and settlement.

Clayton and Anastasia can also serve while facing and working at their own loaded anvil during opening hours. The shared character rig has no distinct smithing clip. Echoes uses an active downward tool stroke (`actionMine`) within 2.1 units, at the side of the exact station, as a visual cue. Standing nearby is insufficient. Echoes never triggers mining or enables a station. Neither smith has an authored work route, so the ordinary counter post remains the fallback. Check whether the motion actually occurs in play.

## Work and evenings

The [schedule](../module/ResidentSchedule.cs) joins the native ordinary selector. A current activity finishes before the next decision, so the 20-minute commute allowance cannot guarantee arrival. Workers walk to sampled points. Away from tills they make small local movements. Clerks hold their post and use native horizontal facing toward the register. Talk can turn them. Each walk has a 60-second scaled timeout. Three failed attempts lead to a 60-second cooldown before retry at a decision boundary. No teleport is requested. Resource workers such as Oscar and Dobbin return to the native work selector at their post. Stock work can choose a nearby resource or continue past a boundary. Counter duty suppresses discretionary native work.

Meals are assumed to happen at work. Echoes schedules no meal break and plays no eating action. During the commute window and shift, hunger starts no new trip home or to an inn. Echoes leaves food, inventory and hunger values unchanged. Native meals resume off duty, including between distinct jobs. Energy drain above 60 during native sleep hours still releases a tired resident for rest. Talk pauses steering. Combat, events and special trees retain native priority.

Outside duty, native meals, rest, conversation and random relaxation supply variation. An identified inn marker requires current service and another 45 minutes of posted coverage at reservation. Native capacity applies per marker. Arrival checks room and staff again. Refusal releases the place and fails that branch. Home meals remain available. No extra seats, room-wide quota, forced nightly visit, mid-meal eviction or guaranteed homeward trip are added.

## Counter references and limitations

Steam 1.2.8 shop scenes provide the stand, table, anvil and wall positions. The register census, counter bounds and trade window hierarchy matched on 1.2.9. Check the opening hours below the station name at the top of the native trade window, including after a language change. Look behind the bars at Crossroads, Greyshore, Ashmire and both Brightoak inns. Check the Brightoak market from the customer approach and the seed stall with the neighboring farm loaded. Check the smithy after Hammer Time and Morwen’s table after Barren Rock Bandits. The standing spots use the staff side inferred from those objects, nearby authored work points and the positions of Clifford and Clayton. Paired workers have separate spots. Mobile clerks temporarily shorten their stopping distance while approaching. An obstructed post can leave a counter closed.

Floor and obstacle checks cannot prove visibility from the gameplay camera, especially beneath awnings. The native left/right cue cannot show a turn directly along the depth axis. Confirm the staff and customer lanes at the Greyshore stall, animal market, seed stall, Morwen’s table and Thieves’ End.

## Copied-save checks still required

Compare the native Trade action label and controller glyph at the Crossroads inn against the two-line option, including pooled reuse, long translations and focus. Check actual Harmony installation, walkable routes, doorways, floors, idle movement, stationary clerks, quest activation, paired shifts, paused sale invalidation and balances. Follow meals, sleep, reservation release, tool use, native chat, combat recovery and scene reload across two days. Check original save and backup hashes. Offline checks do not establish live compatibility.
