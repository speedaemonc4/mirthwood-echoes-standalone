# Mirthwood: Echoes roadmap

## Inbox

- [ ] Ground resident speech and new backstories in the developer’s world history.
  2026-12-16 · Prepare 0.9.4 with Steam 1.2.10 resident profiles and support for upgrading the original 0.9.3 plugin from a fresh profile.
  2026-12-16 · Separate shared beliefs and distant reports from customs tied to recorded origins and trades. Check speaker boundaries and saved histories in both editions.

- [ ] Keep nearby conversations in step with spoken dialogue.
  2026-12-15 · Prepare 0.9.3 for both editions. A fresh profile can upgrade the verified 0.9.2 plugin while preserving modified copies.
  2026-12-15 · Prepare 0.9.2 for both editions. Recognize the original 0.9.1 game plugin on first launch and keep independently modified copies intact.
  2026-12-15 · The next resident caption and its social effect now wait for speech to finish across nearby pairs. Swift can return one wrapped resident reply. Nearby speakers pause for 480 ms and automatic pitch stays within one semitone of the reference voice. Check turn order, captions and playback together in Brightoak.
  2026-12-15 · Eight spoken turns between Drystan and Aldebrand played in order in the Brightoak test. Keep short interjections like Farrah’s “Ah...” with the following words for speech synthesis while preserving the original caption.

- [ ] Reduce dialogue startup time. Target one second from submission to first audible NPC words.
  2026-12-15 · Test Swift’s shared opening before the native reaction, recover unrecognized topics and bound short voice clips. Measure from submission to the first nonzero NPC audio signal with player speech enabled.
  2026-12-15 · Local standalone work adds streamed voice sections, early preparation, immediate selected captions and timing diagnostics. Measure live provider and game audio separately before release.

- [ ] Provide a standalone Windows package with one-key chat setup, built-in speech and private local memory.
  On 2026-12-14 the Windows companion, PostgreSQL and Pocket TTS passed isolated startup, spoken dialogue, shutdown and reopen checks. The cast and narrator generated 33 distinct clips. A live Steam playthrough and provider test remain open.

- [ ] Harden provider switching, quest and recap parsing, group speech and save discovery.
  On 2026-12-14 a Windows WebView fixture confirmed a failed provider switch cannot submit under the old account. Local tests covered fenced quest JSON, malformed group lines and oversized slot numbers. Recap persistence and the full in-game conversation flow still need verification.

- [ ] Offer Ploofy as the default text provider on new setups and link players to its key signup beside the provider settings heading.
  On 2026-11-28 the Ploofy connector was prepared with the Swift model selected and the normal provider settings available. Authenticated Ploofy dialogue awaits the maintainer’s test key.

- [ ] Keep the Windows launch shortcut usable when Echoes updates replace the launcher.
  On 2026-11-29 the updater was changed to refresh a per-user Start menu entry for either runtime and avoid writing to a OneDrive-synced personal Desktop. A Public Desktop shortcut can open the same Start menu entry.

- [ ] Assign each resident a random matching voice in their campaign. Use every voice in each cast before the next round, keep assignments across reloads and save changes, and give replacements their own draw.
  On 2026-11-23 the offline regression covered three rounds for each 16-voice cast, player overrides, roster changes, concurrent draws and recovery after a failed write. Separate processes using Mirthwood’s Mono runtime reopened the same assignments.
  On 2026-11-23 independent review reproduced a second draw for the same resident when another mod changed JSON formatting. The voice pool now controls how it reads and writes resident keys and cast files.
- [ ] Publish Echoes through Main and Beta release channels that the DwemerDistro launcher can select, without automatic publication.
  On 2026-11-28 the release contract was defined: Main is `vX.Y.Z` from `mirthwood-echoes`, Beta is the prerelease `vX.Y.Z-beta.N` from `dev`, and the manifest records `channel` and `release` beside the numeric module version. Offline fixture probes covered the updater and validator manifest rule, the release plan and the builder's argument guards. A package build and a published release remain unverified.

## In progress

- [ ] Open Echoes as an ordinary default-browser page served from DwemerDistro startup to shutdown, without a required companion window, WebView2 or window lease. Keep the no-game installation working and the Start Game wording honest.
  On 2026-11-28 the backend half landed in source: `echoes-runtime.py web start|stop|status` and its separate `capabilities` command, `web-control.py --browser` with `GET /api/control/runtime`, the installer and updater, a `.url` desktop shortcut, and DwemerDistro-Core `start_env` hooks. A disposable `/tmp` fixture covered durability, idempotence, listener users, loopback, switches, Exit, upgrade, a killed supervisor, decoy records, companion conflict and the no-game case. That fixture used a stand-in backend and a stand-in for sudo. The frontend, Launcher and dashboard, the real installer, real dotnet, a browser and Steam are unverified.
  On 2026-11-28 a review correction made the updater choose the shortcut from the installed helper's `capabilities` report. A browser-capable DwemerDistro gets the `.url`. A distro with systemd keeps the companion `.lnk`, and an unreadable report stops the updater without changing the desktop. A failed `web start` now always kills and reaps its own supervisor, and readiness requires that supervisor's live recorded console with the installed application and release. Offline checks covered the updater against a scratch desktop with a stubbed `wsl.exe`, and the helper in a `/tmp` fixture on DwemerAI4Skyrim3. The frontend, Launcher and dashboard changes are now in source and compiled. No visual check, real installer run, browser, Steam or game launch has verified them.

## Completed

- [x] Give each speaking resident their current place, calendar, nearby people, weather and landmarks. Include every knowable event today and the next public notice in private Talk, passing remarks, groups and generated quest dialogue. Preserve interrupted activities, the source of local news, privacy, and evidence of what happened after an earlier plan.
  Copied-save checks covered the Fall 12 joust and Fall 17 festival notices, actual event starts and ends, local weather and company, interrupted work, player-led topics, quest choices and retries on divergent saves.
  On 2026-11-23, Drystan credited Averil for relaying Michael’s streamer and duel accounts. Graham recalled only the exchange he heard after joining. Drystan preserved Michael’s denial and declined to speak for both of them. When Michael said he liked lying low, Drystan withheld the source in the wider group and recalled Averil’s line in private. Anastasia had been absent and said she did not hear Averil.

- [x] Keep incidental resident voices quiet throughout private and group Talk, including text-only conversations, and during generated quest offers. Protect spoken passing replies and the overhead quest farewell until the last word. Resume ambient reactions when the conversation ends.
  On 2026-11-23 a copied game reproduced a resident greeting and a toddler call interrupting Echoes speech. All 23 voice checks passed on the standalone audio build. Private and group farewells played through, and speakers and a nearby bystander stayed quiet across 16 audible clips. When Michael declined Averil’s job, the native offer closed and she said “I understand, friend. Goodbye!” overhead. Normal greetings resumed after the farewell.

- [x] Keep 30 in-game days of ordinary dialogue, compact closed days by listener and preserve character knowledge, promises and major moments. On 2026-11-21 the copied slot kept Michael’s words through day 30. On day 31 Averil remembered plum tart after the original exchange expired. The journal and database checks covered who heard a disclosure, corrected preferences, replay and save rewinds.
  On 2026-11-21 the retention rule changed. Exact dialogue is kept for the current game day. The next day’s journal shows a compact, attributed recap. Searchable recaps last 30 elapsed game days including the day of the conversation. Promises and learned details are available on the day they are spoken.

- [x] Keep complete player drafts, submitted lines and resident speech in one overhead bubble. On 2026-11-21 the copied game compared the native bark with 85% lettering and verified a complete 1,200-character draft, its submitted text, a long italicized reply and all four screen edges. Enter responds or dismisses a farewell directly.
  On 2026-11-21, the copied game also checked the player's lines to Averil and Drystan, the group goodbye and all three waiting dots. The parchment now fits the rendered letters with a small margin, and names wrap as whole words.

- [x] Separate each resident’s daily observations and summaries from their private and group conversations. On 2026-11-21, Averil recalled collecting flour and Drystan recalled hearing it from her in a copied save. The journal and dialogue checks covered older records, two visits on one day, different audiences and an earlier save.

- [x] Start Group Talk with the rebindable **T** key and gather nearby residents at separate reachable spots. On 2026-11-21, the copied game verified typing T, a late arrival and early departure, a spoken goodbye, native relationship changes and saved scoring receipts. Mirthwood uses G for the fourth interaction and placement grid.

- [x] Render player-directed native social cues as the resident’s own words, with physical gestures in italics. On 2026-11-20, Averil stayed with a bereavement and a request for quiet, followed the player into a joke, and opened with a joke and a flirt in the copied save. Mirthwood selected the return cards and the conversation journal matched the displayed lines.

- [x] Pause the selected resident while a Talk reply is pending and cycle one to three periods in their native overhead bubble until the reply appears. On 2026-11-20, an isolated Mirthwood session verified the animation, stationary resident, advancing clock, first reply, cancellation, retry and delayed voice fallback.
