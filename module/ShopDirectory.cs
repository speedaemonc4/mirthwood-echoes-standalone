using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using _Mirthwood.Scripts.Demo.Chat;

namespace Mirthwood.Echoes
{
    // Posted shifts are local knowledge. Only the register can decide attendance.
    internal static class ShopDirectory
    {
        internal static JObject Capture(NPCController speaker, int day)
        {
            if (!ResidentSchedule.Solo || day < 0) return null;
            string id = speaker.CharacterInfo.id;
            string town = WorkRoster.Town(id);
            if (town == null || !WorkRoster.Shifts.Any(s =>
                s.ResidentId == id && s.Name == speaker.CharacterInfo.name?.Trim())) return null;
            var shops = ResidentSchedule.LocalShops(town, day).ToArray();
            if (shops.Length == 0 || shops.Length > 7) return null;

            var residents = UnityEngine.Object.FindObjectsOfType<NPCController>()
                .Where(n => n && n.gameObject.activeInHierarchy && n.CharacterInfo != null)
                .ToLookup(n => n.CharacterInfo.id);
            NPCController Confirm(string key)
            {
                var matches = residents[key];
                if (matches.Count() != 1) return null;
                var actor = matches.First();
                return actor.IsDead || actor.IsDying || string.IsNullOrEmpty(Plugin.Owner(actor)) ? null : actor;
            }
            if (Confirm(id) != speaker) return null;

            var outlets = new JArray();
            foreach (var shifts in shops.OrderBy(s => s[0].RegisterId, StringComparer.Ordinal)) {
                var shop = shifts[0];
                if (shifts.Length > 2 || shifts.Any(s => s.Town != town || s.Workplace != shop.Workplace)) return null;
                var staff = new JArray();
                foreach (var shift in shifts) {
                    var entry = new JObject { ["start"] = shift.Start, ["end"] = shift.End };
                    var actor = Confirm(shift.ResidentId);
                    if (actor && actor.CharacterInfo.name?.Trim() == shift.Name) entry["name"] = shift.Name;
                    staff.Add(entry);
                }
                outlets.Add(new JObject {
                    ["id"] = shop.RegisterId, ["name"] = shop.Workplace,
                    ["hours"] = ResidentSchedule.Hours(shifts), ["shifts"] = staff
                });
            }
            return new JObject { ["town"] = town, ["shops"] = outlets };
        }
    }
}
