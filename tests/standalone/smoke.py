"""Test a fully extracted Windows package in a new per-run profile with loopback providers only."""
import base64
import contextlib
import hashlib
import http.server
import json
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.error
import urllib.request
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from foundation_smoke import fixture_save, free_port, Model
from quest_dialogue import check_quest_guards

here = Path(__file__).resolve().parent
package = Path(sys.argv[1]).resolve()
runner = here / "bin/Release/net10.0-windows/StandaloneSmoke.exe"
subprocess.run(["dotnet", "build", str(here), "-c", "Release", "--nologo"], check=True, timeout=150)
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
port = free_port()


class PrivateModel(Model):
    def do_POST(self):
        if self.headers.get("Authorization") != "Bearer loopback-only":
            return self.send_error(403)
        return super().do_POST()


def api(path, body=None, method=None, status=200, origin=None):
    headers = {"Content-Type": "application/json"}
    if origin:
        headers["Origin"] = origin
    req = urllib.request.Request(f"http://127.0.0.1:{port}"+path, method=method, headers=headers,
                                 data=json.dumps(body).encode() if body is not None else None)
    try:
        response = opener.open(req, timeout=45)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        data = response.read()
        assert response.status == status, (path, response.status, data[:500])
        if "ndjson" in response.headers.get("Content-Type", ""):
            return [json.loads(row) for row in data.splitlines()]
        return json.loads(data) if data else None


@contextlib.contextmanager
def start(root):
    child = subprocess.Popen([runner, package, root, str(port)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
    try:
        assert child.stdout.readline().strip() == "ready", "Windows startup failed"
        yield child
    finally:
        child.stdin.close()
        assert child.wait(timeout=30) == 0
        with socket.socket() as probe:
            assert probe.connect_ex(("127.0.0.1", port)) != 0
        assert not (root / "private profile/postgres/postmaster.pid").exists()


def check_recall(world, say, resident, twin):
    def day(number):
        world["day"] = number
        api("/api/module/heartbeat", dict(version="fixture", world=world))

    def talk(words, reply=None, actor=resident):
        packet = dict(say(words), actor=actor)
        line = reply or "Let me think."
        Model.samples[words] = json.dumps(dict(topic="Small Talk", flow="follow",
                                               warm=line, neutral=line, cool=line, commitments=[]))
        start = len(Model.calls)
        ready = api("/api/dialogue/prepare", packet)
        assert ready["state"] == "ready" and api("/api/dialogue/prepare", packet) == ready
        calls = [c for c in Model.calls[start:] if c["messages"][1]["content"] == words]
        assert len(calls) == 1
        prompt = calls[0]["messages"][0]["content"]
        assert ("Hazy Hag" in prompt) == (actor == resident)
        assert ("marsh around Ashmire" in prompt) == (actor == twin)
        if reply:
            assert api("/api/dialogue/finish", dict(packet, reaction="neutral"))["state"] == "complete"
            return packet["id"]
        prompt = prompt.split("\nRecall: ", 1)[1]
        return json.JSONDecoder().raw_decode(prompt)[0].get("conversationRecaps", [])

    lantern = "Where did you hide the amber lantern?"
    ribbon = "Who took the violet ribbon?"
    locket = "Who took the ivory locket?"
    goblet = "Where is the silver goblet?"
    source = talk(lantern, "Beneath the south bridge.")
    talk(lantern, "Let me think.")
    talk("I lost my coral brooch. Have you seen it?", "Under the bench.")
    talk("I chopped firewood. We picked apples. I lost my velvet cloak. *sighs* Have you spotted it?", "Beside the fountain.")
    talk("The windmill burned down. How are you?", "I am well.")
    talk("Did you see any trout?", "Down by the weir.")
    talk(ribbon, "It was Elin. I was mistaken. Bess took it.")
    talk(locket, "It was Oscar. I take that back.")
    talk(goblet, "*looks away*")
    talk("Where did you stash the brass key?", "Behind the haystack.")
    for place in ("barn", "pond", "mill"):
        talk(f"Have you seen the amber lantern near the {place}?", "No, I haven't.")
    day(11)
    day(14)
    questions = talk(lantern)
    question, = [q for q in questions if q["source"] == source]
    answer, = question["reply"]
    assert question["source"] == answer["source"] == source and question["speakerKey"] == "player"
    assert answer["speakerKey"] == resident and answer["toKey"] == "player" and "south bridge" in answer["note"]
    assert not talk(lantern, actor=twin)
    corrected, = talk(ribbon)
    assert "Bess took it" in str(corrected["reply"]) and "Oscar" not in str(corrected)
    withdrawn, = talk(locket)
    assert "Withdrew" in withdrawn["reply"][0]["correction"]["note"] and "Bess" not in str(withdrawn)
    assert not any(row.get("reply") for row in talk(goblet))
    assert "bench" in str(talk("Where is my coral brooch?"))
    assert "fountain" in str(talk("Where is my velvet cloak?"))
    windmill, = talk("What happened to the windmill?")
    assert "reply" not in windmill
    both = talk("Who took the violet ribbon and where did you stash the brass key?")
    assert len(both) == 2 and "Bess took it" in str(both) and "haystack" in str(both)
    mixed = talk("Did you see any trout, and who took the violet ribbon?")
    assert len(mixed) == 2 and "weir" in str(mixed) and "Bess took it" in str(mixed)
    day(40)
    assert not talk(lantern)
    print("PASS paired recall, attribution, two subjects, corrections, privacy, replay and expiry")


def check(root, model):
    library = root / "Test Library"
    steam = root / "Steam/steamapps"
    steam.mkdir(parents=True)
    (steam / "libraryfolders.vdf").write_text('"path" '+json.dumps(str(library), ensure_ascii=False), encoding="utf8")
    game = library / "steamapps/common/Mirthwood"
    (game / "Mirthwood_Data/Managed").mkdir(parents=True)
    (game / "Mirthwood_Data/Managed/Assembly-CSharp.dll").touch()
    (game / "Mirthwood.exe").touch()
    saves = root / "SaveData"
    saves.mkdir()
    created = "2025-01-02T12:00:00"
    slot = fixture_save(saves, 0, created).rename(saves / "slot0.savegame")
    # Same scene and player throughout. The two Millers even share a native ID.
    save = json.loads(slot.read_bytes())
    rows = save["saveData"]
    west = next(row for row in rows if row["guid"].startswith("West-NPC-NPCController"))
    data = json.loads(west["data"])
    data["characterInfo"]["town"] = 3
    west["data"] = json.dumps(data)
    for owner, town in (("Coast", 2), ("Plains", 1), ("Unknown", None), ("Invalid", 99), ("Conflict", 0)):
        info = dict(name=owner, id=owner)
        if town is not None:
            info["town"] = town
        data = dict(characterInfo=info)
        if owner == "Conflict":
            data["characterData"] = dict(info, town=3)
        rows.append(dict(west, guid=f"{owner}-NPCController-abc", data=json.dumps(data)))
    slot.write_text(json.dumps(save))
    original = slot.read_bytes()
    (saves / "Slot9999999999.savegame").write_text("ignore invalid slot")
    with start(root) as child:
        runtime = api("/api/control/runtime")
        assert runtime["mode"] == "standalone" and runtime["needsProvider"]
        assert api("/api/options")["provider"] == "ploofy"
        assert api("/api/providers/ploofy")["defaultModel"] == "swift"
        api("/api/control/game", {}, status=409)
        api("/api/control/game", {}, status=403, origin="https://example.invalid")
        assert api("/api/control/module", {})["status"] == "ready"
        for entry in json.loads((package / "app/bundle/manifest.json").read_bytes())["files"]:
            assert hashlib.sha256((game / entry["path"]).read_bytes()).hexdigest().upper() == entry["sha256"]
        api("/api/providers/ploofy", {"defaultModel": "swift", "apiKey": "fixture-only"}, "PUT", 204)
        endpoint = f"http://127.0.0.1:{model.server_port}/v1/chat/completions"
        api("/api/providers/openai_compatible", dict(defaultModel="test", memory="journal", endpoint=endpoint, apiKey="loopback-only"), "PUT", 204)
        assert not api("/api/control/runtime")["needsProvider"]
        api("/api/control/game", {})
        assert child.stdout.readline().strip() == "intercepted"
        for _ in range(40):
            if api("/api/control/game")["state"] == "running":
                break
            time.sleep(.05)
        assert api("/api/control/game")["state"] == "running"
        print("PASS clean first run, default Ploofy, module hashes, origin check, simulated Steam launch")
        voices = api("/api/voices")
        assert len(voices["cast"]) == 32 and voices["settings"]["enabled"]
        assert api("/api/voices/status")["connected"]
        for voice, line in [("gb-f01", "Good morning. *She smiles.*"), ("gb-m01", "Good morning.")]:
            audio = api("/api/voices/speech", dict(voice=voice, text=line))
            assert [p["voice"] for p in audio] == ([voice, "narrator"] if "*" in line else [voice])
            for part in audio:
                wav = base64.b64decode(part["audio"])
                assert wav[:4] == b"RIFF" and len(wav) > 4000 and len(set(wav[44:])) > 32
                assert part["cues"] and all(0 <= c["ms"] <= len(wav)/48 and part["start"] < c["end"] <= part["end"] for c in part["cues"])
                print("PASS local speech", part["voice"], len(wav), part["timing"])
        api("/api/voices/speech", dict(voice="unknown", text="test"), status=400)
        api("/api/control/exit", {})
        assert child.wait(timeout=25) == 0
    config = game / "BepInEx/config/mirthwood.echoes.voices.json"
    prior = b'{"enabled":false,"default":{"voice":"gb-f01","pitch":1},"players":{}}'
    config.write_bytes(prior)
    with start(root):
        assert api("/api/control/module", {})["status"] == "ready"
        assert not api("/api/voices")["settings"]["enabled"] and prior == config.read_bytes()
        api("/api/voices/speech", dict(voice="gb-f01", text="test"), status=409)
        profile = api("/api/providers/ploofy")
        assert profile["hasKey"] and "fixture-only" not in str(profile)
        assert not api("/api/control/runtime")["needsProvider"]
        print("PASS clean shutdown, reopen, key masking, pre-existing voice preferences")
        api("/api/saves/refresh", {})
        campaign = api("/api/saves")[0]["id"]
        roster = {p["owner"]:p["key"] for p in api("/api/saves/"+campaign+"/characters")}
        a, twin = roster["East-NPC"], roster["West-NPC"]
        api("/api/options", dict(provider="openai_compatible", replyTokens=80, dailyDays=2), "PUT", 204)
        world = dict(slot=0, created=created, player="p", day=10, memorySession=str(uuid.uuid4()))
        api("/api/module/heartbeat", dict(version="fixture", world=world))
        def say(text):
            return dict(id=str(uuid.uuid4()), campaign=campaign, actor=a, text=text)
        line = say("I promise to deliver flour tomorrow.")
        assert api("/api/dialogue", line)[-1]["type"] == "done"
        assert api("/api/dialogue", line)[-1]["cached"]
        assert len(Model.calls) == 1
        assert "Hazy Hag" in Model.calls[0]["messages"][0]["content"]
        check_quest_guards(api, Model, say, twin, print)
        assert "Hazy Hag" in json.loads(Model.calls[1]["messages"][1]["content"])["resident"]["homeDetail"]
        group = dict(campaign=campaign, actor=a, audience=[a,twin], session=str(uuid.uuid4()))
        for bad in [False, {"speech":"test"}, "x"*651]:
            Model.samples["group speaker"] = json.dumps(dict(words=bad, ownTopic="Small Talk"))
            api("/api/dialogue/group", group, status=502)
        Model.samples["group speaker"] = json.dumps(dict(words="Hello there.", to=twin, ownTopic="Small Talk", farewell="x"*1205))
        result = api("/api/dialogue/group", group)
        assert result["to"] == twin and result["words"] == "Hello there." and result["farewell"] == ""
        assert "Hazy Hag" in json.loads(Model.calls[-1]["messages"][1]["content"])["you"]["homeDetail"]
        Model.samples["group speaker"] = json.dumps(dict(words="Hello.", to=a, ownTopic="Small Talk"))
        for speaker, detail in ((twin, "Ashmire"), (roster["Coast"], "Greyshore"), (roster["Plains"], "Crossroads"),
                                (roster["Unknown"], None), (roster["Invalid"], None), (roster["Conflict"], None)):
            api("/api/dialogue/group", dict(group, actor=speaker, audience=[a, speaker], session=str(uuid.uuid4())))
            messages = Model.calls[-1]["messages"]
            context = json.loads(messages[1]["content"])
            assert context["yourKey"] == speaker and "Hazy Hag" not in str(messages)
            if detail:
                assert detail in context["you"]["homeDetail"]
            else:
                assert "homeDetail" not in context["you"] and "town" not in context["you"]
        Model.samples["passing speaker"] = "Good morning."
        address = dict(id=str(uuid.uuid4()), target=dict(world=world, owner="East-NPC", nativeId="twin"),
                       card="Small Talk", cue="Greet the player.")
        assert api("/api/dialogue/address", address)["line"] == "Good morning."
        assert "Hazy Hag" in json.loads(Model.calls[-1]["messages"][1]["content"])["resident"]["homeDetail"]
        check_recall(world, say, a, twin)
        # Exercise a non-dialogue request even if no asynchronous recap ran.
        story = api(f"/api/saves/{campaign}/characters/{a}/backstory", {})
        assert story["model"] == "journal"
        heading = "Everyday background in the Free Lands"
        details = ("no central government or armies", "little protection from monsters and predators",
                   "Anya", "Elven", "Kelsyr")
        for call in Model.calls:
            system, user = call["messages"]
            expected = 0 if call["model"] == "journal" else 1
            assert system["content"].count(heading) == expected
            assert heading not in user["content"]
            if expected:
                background, separator, instructions = system["content"].partition("\n\n")
                assert separator and instructions and background.startswith(heading)
                assert all(detail in background for detail in details)
                assert not any(place in background for place in ("Hazy Hag", "Brightoak", "Ashmire", "Crossroads", "Greyshore"))
        print("PASS shared world background in dialogue only, excluded from journal")
        assert slot.read_bytes() == original
        print("PASS save import, oversized slot ignored, dialogue replay, group recipient and malformed speech")
        plugin = game / "BepInEx/plugins/MirthwoodEchoes/Mirthwood.Echoes.dll"
        plugin.write_bytes(b"foreign file")
        assert api("/api/control/module", {})["status"] == "conflict"
        api("/api/control/game", {}, status=409)
        assert plugin.read_bytes() == b"foreign file"
        print("PASS independent module preserved")


with tempfile.TemporaryDirectory(dir=sys.argv[2], prefix="Echoes profile ") as folder, \
        http.server.ThreadingHTTPServer(("127.0.0.1", 0), PrivateModel) as model:
    threading.Thread(target=model.serve_forever, daemon=True).start()
    try:
        check(Path(folder).resolve(), model)
    finally:
        model.shutdown()
print("PASS standalone session closed, private database stopped")
