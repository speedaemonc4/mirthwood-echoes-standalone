#nullable enable
using System.Collections.Generic;

namespace Mirthwood.Echoes
{
    internal static class WorkRoster
    {
        internal sealed class Shift
        {
            internal readonly string ResidentId, Name, Role, Workplace, RegisterId;
            internal string Town = string.Empty;
            internal readonly int Start, End;
            internal readonly float X, Y, Z;
            internal readonly bool HasTarget, Serves;

            internal Shift(string residentId, string name, string role, string workplace,
                int startHour, int endHour, float x, float y, float z, string registerId = "")
            {
                ResidentId = residentId;
                Name = name;
                Role = role;
                Workplace = workplace;
                Start = startHour * 60;
                End = endHour * 60;
                X = x;
                Y = y;
                Z = z;
                HasTarget = true;
                RegisterId = registerId;
                Serves = registerId.Length != 0;
            }
        }

        const string Taproom = "Taproom server";

        internal static bool IsTavern(Shift shift) =>
            shift.Serves && shift.RegisterId.Contains("Storefront Inn Variant");

        // Taproom staff cover the register whenever the other attendant is absent.
        internal static bool IsCleaner(Shift shift) => IsTavern(shift) && shift.Role == Taproom;

        internal const string SeedMarket = "Brightoak-Storefront Seeds Variant-3f3ab";

        // The native absolute day starts at zero and continues across seasons and years.
        internal static bool Scheduled(Shift shift, int day)
        {
            if (shift.RegisterId != SeedMarket) return true;
            if (day < 0) return false;
            return shift.ResidentId == (day % 7 < 3
                ? "8344e56d-74d7-4893-9d15-739eb647f0b2"  // Kimberley
                : "8e0e32ff-4c3f-4c75-af76-72a763a6f6ba"); // Averil
        }

        internal static bool Active(Shift shift, int minute)
        {
            if (minute < 0 || minute >= 1440) return false;
            if (shift.Start > shift.End) return minute >= shift.Start || minute < shift.End;
            return minute >= shift.Start && minute < shift.End;
        }

        // Steam 1.2.8 and 1.2.9 world coordinates (X, elevation, Z). Site centres need a reachable
        // floor sample. Service coordinates are individual standing spots beside the
        // till, including the authored stationary placements of Clifford and Clayton.
        // Character IDs are opaque strings, including Isolda's non-GUID identifier.
        internal static readonly Shift[] Shifts = Build();

        // The level4 settlement groups, including residents nested under quest
        // listeners, are more specific than the catalogue's default Brightoak.
        internal static string? Town(string residentId)
        {
            foreach (var shift in Shifts)
                if (shift.ResidentId == residentId) return shift.Town;
            return null;
        }

        static Shift[] Build()
        {
            var shifts = new List<Shift>();
            void Settlement(string town, params Shift[] members)
            {
                foreach (var member in members) {
                    member.Town = town;
                    shifts.Add(member);
                }
            }

            Settlement("Brightoak",
            new Shift("2bd29d3b-f548-4823-8b24-300b063a3a3e", "Bentley", "Merchant", "General store",
                9, 14, -168.02f, 0.022f, -127.40f, "Brightoak-Storefront General Variant-be514"),
            new Shift("1e4458b5-3626-4487-8030-f7ce3bf95cc2", "Farrah", "Relief merchant", "General store",
                12, 17, -166.00f, 0.022f, -127.40f, "Brightoak-Storefront General Variant-be514"),
            new Shift("41e8f724-3eca-486a-9910-a108e4b51bcb", "Clifford", "Bartender", "Bog & Briar",
                12, 22, -172.034f, 0.009f, -102.324f, "Brightoak-Storefront Inn Variant-13639"),
            new Shift("efe1fb7e-0dc8-4471-bff3-7ba370189ca0", "Meriel", "Herbalist", "Brightoak herb patch",
                8, 10, -151.72f, -0.06f, -133.12f),
            new Shift("efe1fb7e-0dc8-4471-bff3-7ba370189ca0", "Meriel", Taproom, "Bog & Briar",
                12, 22, -173.61f, -0.06f, -102.05f, "Brightoak-Storefront Inn Variant-13639"),
            new Shift("16ffcde3-d58f-47c8-b29d-465748938b27", "Allura", "Bard", "Bog & Briar common room",
                18, 21, -166.75f, 0.08f, -102.59f),
            new Shift("f7ed17bb-acd4-45ba-a050-96eb2950972a", "Lena", "Host", "Hazy Hag",
                12, 22, -141.3f, 0.03f, -141.84f, "Brightoak-Storefront Inn Variant (1)-d1dc2"),
            new Shift("3c4867ad-37cf-405f-9fa9-12d8043e20b6", "Nicolas", Taproom, "Hazy Hag",
                12, 22, -140.05f, 0.03f, -141.84f, "Brightoak-Storefront Inn Variant (1)-d1dc2"),
            new Shift("09dc4ede-0e51-42d2-9db8-9b61c697d3b5", "Holden", "Rancher", "Brightoak pasture",
                6, 8, -133.88f, -0.06f, -159.9f),
            new Shift("09dc4ede-0e51-42d2-9db8-9b61c697d3b5", "Holden", "Livestock trader", "Animal market",
                9, 17, -112.11f, 0.022f, -151.78f, "Brightoak-Storefront Animals Variant-5003e"),
            new Shift("8344e56d-74d7-4893-9d15-739eb647f0b2", "Kimberley", "Seed seller", "Seed market",
                9, 17, -112.91f, 0.022f, -78.78f, "Brightoak-Storefront Seeds Variant-3f3ab"),
            new Shift("92f14ad3-3d00-414b-a341-0d3316c6e7b1", "Clayton", "Blacksmith", "Brightoak smithy",
                9, 17, -203.06f, 0.097f, -151.77f, "Brightoak-Storefront Base Blacksmith-67355"),
            new Shift("998fa0a8-8bad-4e7f-b0e5-f64617e5b16a", "Eliza", "Seamstress", "Brightoak marketplace",
                9, 16, -184f, 0f, -128.37f),
            new Shift("baf90f64-8586-401c-8ff8-e68ed4b70607", "Edvin", "Tax collector", "Brightoak market accounts",
                9, 15, -183.12f, 0.69f, -127.79f),
            new Shift("e6b051f9-b450-4082-afa9-68caa0fbad48", "Gage", "Instructor", "Training grounds",
                8, 14, -228.13f, -0.01f, -69.02f),
            new Shift("2b63bd9b-142d-4237-bb1c-f1f40c698fbe", "Conrad", "Marshal", "Jousting arena",
                13, 18, -85.02f, 0.01f, -151.94f),
            new Shift("b9c0b849-9d66-4a51-9b13-f90d528eb52a", "Renoldus", "Poultry farmer", "Brightoak farm",
                7, 15, -123.32f, -0.06f, -46.13f),
            new Shift("8e0e32ff-4c3f-4c75-af76-72a763a6f6ba", "Averil", "Seed seller", "Seed market",
                9, 17, -114.25f, 0.022f, -78.73f, "Brightoak-Storefront Seeds Variant-3f3ab"),
            new Shift("1e211a6d-69cc-49a5-a351-7b6fa4852884", "Aldebrand", "Livestock trader", "Animal market",
                9, 17, -110.06f, 0.022f, -151.78f, "Brightoak-Storefront Animals Variant-5003e"),
            new Shift("850484d4-c912-4e3c-a8af-8a8d891be5c8", "Brigette", "Baker", "Brightoak bakehouse",
                5, 11, -201.45f, -0.06f, -130.02f),
            new Shift("e76010ab-eedc-49b0-bc40-984d0fbc6987", "Hale", "Baker", "Brightoak bakehouse",
                11, 17, -201.45f, -0.06f, -130.02f),
            new Shift("027b7d51-95c4-4079-8c91-7f34aa887bb1", "Jeanna", "Herbalist", "Brightoak herb patch",
                12, 17, -151.72f, -0.06f, -133.12f),
            new Shift("284da8a1-b194-4285-abf3-950ffb1cf8f1", "Graham", "Hunter", "Brightoak hunting ground",
                6, 11, -185.6f, -0.06f, -51.1f),
            new Shift("fc67f14a-cf1b-4c15-b99c-016f14f79795", "Brandyn", "Hunter", "Brightoak hunting ground",
                12, 17, -185.6f, -0.06f, -51.1f),
            new Shift("4c19b840-0e17-48fe-a909-31e4ea967dd0", "Oscar", "Miner", "Brightoak ore field",
                7, 14, -183f, -0.06f, -67f),
            new Shift("8c8edd36-cf3d-4538-9f7e-b6ddf1816729", "Dobbin", "Woodcutter", "Brightoak west woodlot",
                7, 12, -237.52f, -0.06f, -163.18f),
            new Shift("8c8edd36-cf3d-4538-9f7e-b6ddf1816729", "Dobbin", "Woodcutter", "Brightoak north woodlot",
                12, 15, -169.23f, -0.06f, -89.34f),
            new Shift("79f2fd69-db6b-4711-aa0a-d1ab78721c76", "Emerson", "Guard", "West watch post",
                6, 12, -194.88f, -0.06f, -167.39f),
            new Shift("05ec6e77-0667-4054-8d69-d4438248734d", "Harlow", "Guard", "West watch post",
                14, 20, -189.34f, -0.06f, -167.49f),
            new Shift("3257765f-a2b5-492f-a38c-6d691c065acd", "Drystan", "Guard", "Brightoak morning watch",
                6, 11, -228.83f, -0.06f, -72.74f),
            new Shift("3257765f-a2b5-492f-a38c-6d691c065acd", "Drystan", "Guard", "Brightoak east watch",
                11, 14, -60.3f, -0.06f, -130.25f),
            new Shift("cc970a0c-bfe9-4df0-8985-40de8344353a", "Edgar", "Guard", "Brightoak afternoon watch",
                14, 19, -149.67f, -0.06f, -79.77f),
            new Shift("cc970a0c-bfe9-4df0-8985-40de8344353a", "Edgar", "Guard", "Brightoak evening watch",
                19, 22, -228.83f, -0.06f, -72.74f));

            Settlement("Crossroads",
            new Shift("8933a0cf-74d6-4553-943a-90347241b4d8", "Boggo", "Bartender", "Crossroads Inn",
                12, 22, 515.53f, 3f, -133.52f, "Lonely Plains-Storefront Inn Variant (2)-fb9fc"),
            new Shift("e4293d1d-dbfa-4e39-a2ac-1de65df0d8a4", "Helen", "Baker", "Crossroads bakery",
                7, 11, 505.34f, 2.99f, -136.13f),
            new Shift("e4293d1d-dbfa-4e39-a2ac-1de65df0d8a4", "Helen", Taproom, "Crossroads Inn",
                12, 22, 516.74f, 3f, -133.52f, "Lonely Plains-Storefront Inn Variant (2)-fb9fc"),
            new Shift("c86259bd-b51b-4592-b030-2ecf9e7ca040", "Anastasia", "Blacksmith", "Crossroads smithy",
                9, 17, 533.74f, 3.01f, -136.75f, "Lonely Plains-Storefront Base Blacksmith-fa74c"),
            new Shift("6aa91e5d-d331-4d29-b829-0117be28281b", "Fiora", "Grower", "Crossroads fields",
                7, 15, 514.21f, 2.99f, -152.63f),
            new Shift("7e82efb8-f64a-4ff5-b94e-d2d406e52507", "Milo", "Guard", "Crossroads east watch",
                14, 19, 539.02f, 2.99f, -158.68f),
            new Shift("7e82efb8-f64a-4ff5-b94e-d2d406e52507", "Milo", "Guard", "Crossroads west watch",
                19, 22, 485.02f, 2.99f, -145.28f));

            Settlement("Greyshore",
            new Shift("7f4dcf60-7e8d-467d-9171-3e16b600cf24", "Annora", "Merchant", "Greyshore general store",
                9, 15, 944.55f, 4.1f, 135.75f, "Stormreach Coast-Storefront General Variant (1)-d0f64"),
            new Shift("ed8bee15-08c7-4895-b3c3-501a341034c9", "Anne", "Herbalist", "Greyshore herb patch",
                8, 12, 895.62f, 4.1f, 85.86f),
            new Shift("ed8bee15-08c7-4895-b3c3-501a341034c9", "Anne", "Relief merchant", "Greyshore general store",
                14, 17, 945.8f, 4.1f, 136.03f, "Stormreach Coast-Storefront General Variant (1)-d0f64"),
            new Shift("5b78bc75-6ae4-47ef-be10-56bc9277dd40", "Joan", "Bartender", "Greyshore inn",
                12, 22, 942.98f, 4.04f, 146.5f, "Stormreach Coast-Storefront Inn Variant (2)-8d055"),
            new Shift("6d057304-03da-4ace-bcdc-7240264f6a86", "Pascal", Taproom, "Greyshore inn",
                12, 22, 941.67f, 4.142f, 146.43f, "Stormreach Coast-Storefront Inn Variant (2)-8d055"),
            new Shift("69a8c67e-a7e5-43de-bef2-4f3dbc1adfda", "Hamlin", "Guard", "Greyshore town watch",
                14, 19, 907.28f, 4.1f, 130.52f),
            new Shift("69a8c67e-a7e5-43de-bef2-4f3dbc1adfda", "Hamlin", "Guard", "Greyshore evening watch",
                19, 22, 931.5f, 4.1f, 138.58f),
            new Shift("f40a8998-d07a-4bdc-914c-efcd1e52865f", "Leif", "Hunter", "Greyshore hunting ground",
                6, 12, 875.82f, 4.1f, 81.96f),
            new Shift("6d057304-03da-4ace-bcdc-7240264f6a86", "Pascal", "Woodcutter", "Greyshore woodland",
                7, 9, 839.42f, 4.1f, 69.76f),
            new Shift("3000574f-d422-4c4f-82d1-16d37ba174aa", "Sybilla", "Farm helper", "Greyshore farm stores",
                9, 13, 998.36f, -1.05f, 123.63f));

            Settlement("Ashmire",
            new Shift("b15af348-94bd-4ae7-be07-c2c231263bbf", "Ivar", "Bartender", "Ashmire Inn",
                12, 22, 212.5f, 1.92f, -228.9f, "Ashmire-Storefront Inn Variant (2)-e3108"),
            new Shift("e84a4f59-1626-40c8-95c6-7336be1d6a34", "Petra", "Herbalist", "Ashmire herb patch",
                8, 10, 247.3f, 1.98f, -201.66f),
            new Shift("e84a4f59-1626-40c8-95c6-7336be1d6a34", "Petra", Taproom, "Ashmire Inn",
                12, 22, 211.20f, 1.902f, -228.95f, "Ashmire-Storefront Inn Variant (2)-e3108"),
            new Shift("0522ce9f-0dd4-434f-b25d-83545584c4a3", "Peppin", "Miner", "Ashmire ore field",
                7, 14, 164.9f, 1.98f, -192.76f),
            new Shift("45cf56bd-f42d-4434-a87e-d3e2ca7264b8", "Rogue", "Tracker", "Ashmire southern trail",
                6, 12, 179.9f, 1.92f, -262.35f),
            new Shift("75ca474d-202c-4021-8599-ec422a9317e4", "Finnian", "Guard", "Ashmire town watch",
                14, 19, 167.98f, 1.98f, -211.24f),
            new Shift("75ca474d-202c-4021-8599-ec422a9317e4", "Finnian", "Guard", "Ashmire evening watch",
                19, 22, 247.6f, 1.98f, -234.86f),
            new Shift("a9348c12-d8e5-4055-97fd-aaf919900880", "Wolf", "Woodcutter", "Ashmire woodlot",
                7, 15, 233.6f, 1.98f, -169.86f));

            Settlement("Morwen Plains",
            new Shift("0e2c84a3-ebda-441b-b852-f3a032b88938", "Morwen", "Remedy seller", "Morwen's shop",
                9, 17, 410.04f, 0f, -87.63f, "Lonely Plains-Storefront Base-92574"));

            Settlement("Crimson Farms",
            new Shift("79f7ebea-9c04-4d0d-8a7b-88f1fd602714", "Sigrid", "Grower", "Crimson Field Farms",
                6, 14, 637.09f, 0f, -86.76f),
            new Shift("87766da9-cbb4-4289-8bb6-def98bc08e96", "Arne", "Mill hand", "Crimson windmill",
                8, 15, 669.76f, -0.01f, -78.53f),
            new Shift("7b9eff6c-741d-4bb4-8c1e-9676f66a41ea", "Jane", "Garden helper", "Crimson Field Farms",
                10, 12, 627.97f, 0f, -80.88f));

            Settlement("Winery",
            new Shift("daff7a20-9636-46c8-b75a-8166f808a0b5", "Godfrey", "Grower", "Vinter's Vale vineyard",
                6, 11, 271.2f, 0.01f, 40.69f),
            new Shift("27ecbc6e-5e07-494c-9102-ddb5292a03de", "Eloise", "Harvest sorter", "Vinter's Vale vineyard",
                11, 17, 271.2f, 0.01f, 40.69f),
            new Shift("a028c61d-b34e-4094-87ea-56bbe8a66a60", "Emeric", "Woodcutter", "Vinter's Vale timber yard",
                7, 14, 271.2f, 0.01f, 40.69f),
            new Shift("4b5d6458-fc8b-4ddb-93ae-9742c0a03b66", "Bran", "Guard", "Winery east watch",
                14, 19, 334.3f, 0.01f, 51.42f),
            new Shift("4b5d6458-fc8b-4ddb-93ae-9742c0a03b66", "Bran", "Guard", "Winery west watch",
                19, 22, 247f, 0.01f, 47.29f));

            Settlement("Mirthwood Hunter",
            new Shift("eb8008ec-11fd-4f4d-9ae2-0cfa59e747f2", "Richard", "Hunter", "Forest hunting ground",
                6, 12, 76.27f, 0.01f, 94.11f),
            new Shift("eb8008ec-11fd-4f4d-9ae2-0cfa59e747f2", "Richard", "Hide preparer", "Hunter's Hut",
                14, 16, 18f, 0f, 78f));

            Settlement("Foothills NPC",
            new Shift("812c2706-a95c-4ba9-a2fa-8690cdd4603e", "Baldwin", "Miner", "Foothills ore field",
                7, 14, -56.54f, 0.03f, 233.37f));

            Settlement("Foothills Hermit",
            new Shift("5d11bf7a-5231-4ae6-9d81-a520840bf476", "Hermy", "Woodcutter", "Hermit's Hut woodlot",
                8, 14, -447.88f, 0.01f, 172.7f));

            Settlement("Thieves' End",
            new Shift("3257765f-a2b5-492f-a38c-6d691c065qwe", "Isolda", "Provision keeper", "Thieves' End store",
                12, 18, 503.23f, 4f, 123.3f, "Foothills-Storefront Base-961d7"),
            new Shift("8344e56d-74d7-4893-9d15-739eb647f0c3", "Cedric", "Supply runner", "Camp stores",
                9, 11, 468.44f, 4.05f, 126.76f),
            new Shift("6c7e18d6-a6a0-43dc-b602-69ae34e96833", "Trea", "Camp errands", "Camp common area",
                11, 12, 468.91f, 3.94f, 121.69f));
            return shifts.ToArray();
        }
    }
}
