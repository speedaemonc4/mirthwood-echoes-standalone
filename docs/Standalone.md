# Mirthwood: Echoes
How to install and play the Windows standalone edition

You need Windows 10 or 11 (64-bit), Mirthwood installed through Steam,
and access to a text provider. Ploofy is the default. You can choose
another provider in Echoes.

## 1. Install Echoes

1. Close Mirthwood and any other Echoes window, including the one in
   Dwemer Distro. Keep Steam available.
2. Right-click the downloaded ZIP and choose Extract All. Pick a short
   local folder you can write to, such as D:\Games\Echoes. The Echoes
   folder can be anywhere on your PC, separate from the game.
3. Open the extracted folder. Keep its contents together. Double-click
   Mirthwood.Echoes.Play.exe. Give it a moment on the first launch.
4. Echoes looks for your Steam installation. If asked, select the
   Mirthwood folder containing Mirthwood.exe.

Echoes installs and checks its game plugin and BepInEx automatically.
The local server, database, .NET runtimes and speech engine are included.
You can skip Dwemer Distro, WSL and separate voice downloads.

## 2. Set up dialogue and voices

1. In LLM Provider / Models, choose Ploofy. Click its logo to visit
   Ploofy and request access or create a key if you need one.
2. Paste your API key, leave the model on swift and click Save changes.
   If you use another provider, choose it and enter its connection details.
3. In Voice TTS, turn speech on to hear residents. You can preview
   voices and pick a voice for your character.

Speech runs on your PC. Your selected text provider receives dialogue
and memory requests. Ploofy needs an internet connection and a valid
key. Provider limits and charges may apply. Keep your key private.

## 3. Play

1. Click Start Game in Echoes. Leave the Echoes window open while
   playing. Minimizing or closing it stops the local services. If the
   controls open in a browser, keep the small Echoes window open too.
2. Load your save, approach a resident and choose Talk. Type a line
   and press Enter. Put actions between asterisks, like *I smile.*
3. Walk through a busy square to hear passing remarks and conversations.
4. When you finish, close the game first, then click Exit in Echoes.

On later visits, open Mirthwood.Echoes.Play.exe and click Start Game.
You can make a desktop shortcut to the EXE. Keep the EXE in its folder.

## Updating or switching editions

Close the game and Echoes first. Extract the entire new ZIP into a
fresh folder, then launch the new EXE. Update any shortcut you made.
Keep your old folder until you have checked the new version.

Echoes reads existing Mirthwood saves. It keeps your standalone settings,
journal and keys in %LOCALAPPDATA%\MirthwoodEchoes\Standalone. Keep
this folder when updating. Back it up with Echoes closed. Windows
protects the provider key for your account. The standalone edition has
its own journal. Dwemer history and keys stay with Dwemer. Both editions
share the Steam game folder. Run only one at a time.

## If something goes wrong

- If the game is running, close it and click Check module in Echoes.
- If Echoes reports an independently changed file, back up your mods
  and review the file it names before replacing anything.
- If files are missing or the path is unsupported, extract the whole
  ZIP again into a short local folder using ordinary letters.
- If residents are silent, check Voice TTS and make sure the Echoes
  window is still open. Check Diagnostics for the server and game status.
