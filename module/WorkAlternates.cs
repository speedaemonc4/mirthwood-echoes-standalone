#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mirthwood.Echoes
{
    internal static class AlternatePositions
    {
        // World feet on the 1.2.9 baked mesh. A shift can share its resident or
        // counter with another shift. Callers must treat the arrays as read-only
        // and check each candidate against the loaded scene before use.
        static readonly Dictionary<(string, int), Vector3[]> Posts = new Dictionary<(string, int), Vector3[]> {
            // Bentley - General store
            [("2bd29d3b-f548-4823-8b24-300b063a3a3e", 540)] = new[] { new Vector3(-168.586f, 0.022f, -126.834f), new Vector3(-167.714f, 0.022f, -126.661f), new Vector3(-168.6f, 0.022f, -127.555f) },
            // Farrah - General store
            [("1e4458b5-3626-4487-8030-f7ce3bf95cc2", 720)] = new[] { new Vector3(-166.36f, 0.022f, -126.389f), new Vector3(-165.207f, 0.022f, -126.791f), new Vector3(-165.869f, 0.022f, -126.409f) },
            // Clifford - Bog & Briar
            [("41e8f724-3eca-486a-9910-a108e4b51bcb", 720)] = new[] { new Vector3(-172.59f, 0.022f, -102.35f), new Vector3(-172.22f, 0.022f, -101.68f) },
            // Meriel - Brightoak herb patch
            [("efe1fb7e-0dc8-4471-bff3-7ba370189ca0", 480)] = new[] { new Vector3(-152.831f, 0.022f, -132.822f), new Vector3(-152.018f, 0.022f, -134.231f), new Vector3(-150.609f, 0.022f, -133.418f) },
            // Meriel - Bog & Briar
            [("efe1fb7e-0dc8-4471-bff3-7ba370189ca0", 720)] = new[] { new Vector3(-174.18f, 0.022f, -101.68f), new Vector3(-173.15f, 0.022f, -101.66f) },
            // Allura - Bog & Briar common room
            [("16ffcde3-d58f-47c8-b29d-465748938b27", 1080)] = new[] { new Vector3(-167.048f, 0.022f, -103.701f), new Vector3(-165.937f, 0.022f, -101.777f), new Vector3(-165.56f, 0.022f, -103.503f) },
            // Lena - Hazy Hag
            [("f7ed17bb-acd4-45ba-a050-96eb2950972a", 720)] = new[] { new Vector3(-142.073f, 0.022f, -141.633f), new Vector3(-141.82f, 0.022f, -142.08f), new Vector3(-142.507f, 0.022f, -142.08f) },
            // Nicolas - Hazy Hag
            [("3c4867ad-37cf-405f-9fa9-12d8043e20b6", 720)] = new[] { new Vector3(-139.277f, 0.022f, -141.633f), new Vector3(-139.53f, 0.022f, -142.08f), new Vector3(-139.084f, 0.022f, -142.08f) },
            // Holden - Brightoak pasture
            [("09dc4ede-0e51-42d2-9db8-9b61c697d3b5", 360)] = new[] { new Vector3(-134.991f, 0.022f, -159.602f), new Vector3(-134.178f, 0.022f, -161.011f), new Vector3(-132.769f, 0.036f, -160.198f) },
            // Holden - Animal market
            [("09dc4ede-0e51-42d2-9db8-9b61c697d3b5", 540)] = new[] { new Vector3(-111.903f, 0.022f, -151.007f), new Vector3(-112.883f, 0.022f, -151.573f), new Vector3(-111.955f, 0.022f, -152.36f) },
            // Kimberley - Seed market
            [("8344e56d-74d7-4893-9d15-739eb647f0b2", 540)] = new[] { new Vector3(-112.344f, 0.022f, -78.214f), new Vector3(-113.286f, 0.022f, -78.311f), new Vector3(-112.737f, 0.022f, -77.534f) },
            // Clayton - Brightoak smithy
            [("92f14ad3-3d00-414b-a341-0d3316c6e7b1", 540)] = new[] { new Vector3(-202.494f, 0.022f, -152.336f), new Vector3(-202.353f, 0.022f, -151.063f), new Vector3(-201.823f, 0.022f, -153.007f) },
            // Eliza - Brightoak marketplace
            [("998fa0a8-8bad-4e7f-b0e5-f64617e5b16a", 540)] = new[] { new Vector3(-183.004f, 0.022f, -128.945f), new Vector3(-181.621f, 0.022f, -128.057f), new Vector3(-186.217f, 0.022f, -129.288f) },
            // Edvin - Brightoak market accounts
            [("baf90f64-8586-401c-8ff8-e68ed4b70607", 540)] = new[] { new Vector3(-182.17f, 0.022f, -129.435f), new Vector3(-180.903f, 0.022f, -128.708f), new Vector3(-180.959f, 0.022f, -130.606f) },
            // Gage - Training grounds
            [("e6b051f9-b450-4082-afa9-68caa0fbad48", 480)] = new[] { new Vector3(-227.832f, 0.022f, -70.131f), new Vector3(-229f, 0.022f, -67f), new Vector3(-227f, 0.022f, -67f) },
            // Conrad - Jousting arena
            [("2b63bd9b-142d-4237-bb1c-f1f40c698fbe", 780)] = new[] { new Vector3(-86.131f, 0.022f, -151.642f), new Vector3(-85.318f, 0.022f, -153.051f), new Vector3(-83.909f, 0.022f, -152.238f) },
            // Renoldus - Brightoak farm
            [("b9c0b849-9d66-4a51-9b13-f90d528eb52a", 420)] = new[] { new Vector3(-122.88f, 0.038f, -47.192f), new Vector3(-122.88f, 0.048f, -45.068f), new Vector3(-124.431f, 0.062f, -45.832f) },
            // Averil - Seed market
            [("8e0e32ff-4c3f-4c75-af76-72a763a6f6ba", 540)] = new[] { new Vector3(-114.816f, 0.022f, -78.164f), new Vector3(-115.487f, 0.022f, -77.493f), new Vector3(-115.636f, 0.022f, -78.156f) },
            // Aldebrand - Animal market
            [("1e211a6d-69cc-49a5-a351-7b6fa4852884", 540)] = new[] { new Vector3(-109.567f, 0.022f, -151.134f), new Vector3(-110.46f, 0.022f, -151.087f), new Vector3(-110.46f, 0.022f, -152.473f) },
            // Brigette - Brightoak bakehouse
            [("850484d4-c912-4e3c-a8af-8a8d891be5c8", 300)] = new[] { new Vector3(-202.15f, 0.034f, -130.932f), new Vector3(-200.3f, 0.045f, -130.02f), new Vector3(-202.446f, 0.046f, -129.445f) },
            // Hale - Brightoak bakehouse
            [("e76010ab-eedc-49b0-bc40-984d0fbc6987", 660)] = new[] { new Vector3(-201.152f, 0.053f, -128.909f), new Vector3(-200.876f, 0.032f, -131.406f), new Vector3(-203.334f, 0.041f, -129.772f) },
            // Jeanna - Brightoak herb patch
            [("027b7d51-95c4-4079-8c91-7f34aa887bb1", 720)] = new[] { new Vector3(-152.16f, 0.022f, -132.058f), new Vector3(-153.019f, 0.022f, -133.87f), new Vector3(-150.421f, 0.033f, -132.37f) },
            // Graham - Brightoak hunting ground
            [("284da8a1-b194-4285-abf3-950ffb1cf8f1", 360)] = new[] { new Vector3(-186.711f, 0.022f, -50.802f), new Vector3(-185.898f, 0.022f, -52.211f), new Vector3(-184.489f, 0.022f, -51.398f) },
            // Brandyn - Brightoak hunting ground
            [("fc67f14a-cf1b-4c15-b99c-016f14f79795", 720)] = new[] { new Vector3(-184.688f, 0.025f, -50.4f), new Vector3(-184.85f, 0.022f, -52.399f), new Vector3(-186.899f, 0.022f, -51.85f) },
            // Oscar - Brightoak ore field
            [("4c19b840-0e17-48fe-a909-31e4ea967dd0", 420)] = new[] { new Vector3(-183.529f, 0.022f, -68.043f), new Vector3(-182.702f, 0.022f, -65.889f), new Vector3(-181.889f, 0.022f, -67.298f) },
            // Dobbin - Brightoak west woodlot
            [("8c8edd36-cf3d-4538-9f7e-b6ddf1816729", 420)] = new[] { new Vector3(-235.52f, 0.022f, -163.18f), new Vector3(-235.52f, 0.022f, -161.18f), new Vector3(-234.52f, 0.022f, -162.18f) },
            // Dobbin - Brightoak north woodlot
            [("8c8edd36-cf3d-4538-9f7e-b6ddf1816729", 720)] = new[] { new Vector3(-170.341f, 0.022f, -89.042f), new Vector3(-168.932f, 0.022f, -88.229f), new Vector3(-169.528f, 0.022f, -90.451f) },
            // Emerson - West watch post
            [("79f2fd69-db6b-4711-aa0a-d1ab78721c76", 360)] = new[] { new Vector3(-194.582f, 0.009f, -168.501f), new Vector3(-195.991f, 0.02f, -167.092f), new Vector3(-194.582f, 0.02f, -166.279f) },
            // Harlow - West watch post
            [("05ec6e77-0667-4054-8d69-d4438248734d", 840)] = new[] { new Vector3(-189.638f, 0.022f, -166.379f), new Vector3(-190.451f, 0.022f, -167.788f), new Vector3(-189.19f, 0.029f, -168.63f) },
            // Drystan - Brightoak morning watch
            [("3257765f-a2b5-492f-a38c-6d691c065acd", 360)] = new[] { new Vector3(-228.532f, 0.022f, -71.629f), new Vector3(-229.826f, 0.032f, -73.315f), new Vector3(-228.39f, 0.059f, -73.802f) },
            // Drystan - Brightoak east watch
            [("3257765f-a2b5-492f-a38c-6d691c065acd", 660)] = new[] { new Vector3(-61.411f, 0.022f, -129.952f), new Vector3(-60.002f, 0.028f, -131.361f), new Vector3(-60.002f, 0.033f, -129.139f) },
            // Edgar - Brightoak afternoon watch
            [("cc970a0c-bfe9-4df0-8985-40de8344353a", 840)] = new[] { new Vector3(-150.781f, 0.022f, -79.472f), new Vector3(-149.968f, 0.022f, -80.881f), new Vector3(-148.559f, 0.022f, -79.472f) },
            // Edgar - Brightoak evening watch
            [("cc970a0c-bfe9-4df0-8985-40de8344353a", 1140)] = new[] { new Vector3(-229.53f, 0.033f, -71.828f), new Vector3(-227.768f, 0.054f, -72.3f), new Vector3(-228.83f, 0.036f, -75.74f) },
            // Boggo - Crossroads Inn
            [("8933a0cf-74d6-4553-943a-90347241b4d8", 720)] = new[] { new Vector3(514.757f, 3.102f, -133.313f), new Vector3(514.28f, 3.102f, -133.52f) },
            // Helen - Crossroads bakery
            [("e4293d1d-dbfa-4e39-a2ac-1de65df0d8a4", 420)] = new[] { new Vector3(505.722f, 3.102f, -134.817f), new Vector3(506.451f, 3.102f, -136.428f), new Vector3(505.042f, 3.102f, -137.241f) },
            // Helen - Crossroads Inn
            [("e4293d1d-dbfa-4e39-a2ac-1de65df0d8a4", 720)] = new[] { new Vector3(517.513f, 3.102f, -133.313f), new Vector3(517.99f, 3.102f, -133.52f) },
            // Anastasia - Crossroads smithy
            [("c86259bd-b51b-4592-b030-2ecf9e7ca040", 540)] = new[] { new Vector3(533.947f, 3.022f, -135.977f), new Vector3(534.046f, 3.025f, -137.489f), new Vector3(533.174f, 3.038f, -137.316f) },
            // Fiora - Crossroads fields
            [("6aa91e5d-d331-4d29-b829-0117be28281b", 420)] = new[] { new Vector3(514.387f, 3.12f, -151.437f), new Vector3(513.31f, 3.079f, -153.38f), new Vector3(515.36f, 3.091f, -152.63f) },
            // Milo - Crossroads east watch
            [("7e82efb8-f64a-4ff5-b94e-d2d406e52507", 840)] = new[] { new Vector3(538.993f, 2.767f, -157.508f), new Vector3(537.885f, 2.849f, -158.544f), new Vector3(540.16f, 2.674f, -158.53f) },
            // Milo - Crossroads west watch
            [("7e82efb8-f64a-4ff5-b94e-d2d406e52507", 1140)] = new[] { new Vector3(484.459f, 2.737f, -144.231f), new Vector3(483.909f, 2.669f, -145.578f), new Vector3(485.595f, 2.592f, -146.276f) },
            // Annora - Greyshore general store
            [("7f4dcf60-7e8d-467d-9171-3e16b600cf24", 540)] = new[] { new Vector3(943.915f, 4.022f, 135.263f), new Vector3(944.757f, 4.022f, 136.523f), new Vector3(944.03f, 4.022f, 136.05f) },
            // Anne - Greyshore herb patch
            [("ed8bee15-08c7-4895-b3c3-501a341034c9", 480)] = new[] { new Vector3(896.821f, 2.721f, 86.112f), new Vector3(897.342f, 3.12f, 87.469f), new Vector3(897.502f, 2.542f, 84.343f) },
            // Anne - Greyshore general store
            [("ed8bee15-08c7-4895-b3c3-501a341034c9", 840)] = new[] { new Vector3(946.573f, 4.022f, 135.823f), new Vector3(945.8f, 4.022f, 136.83f), new Vector3(947.249f, 4.022f, 136.418f) },
            // Joan - Greyshore inn
            [("5b78bc75-6ae4-47ef-be10-56bc9277dd40", 720)] = new[] { new Vector3(943.753f, 4.142f, 146.707f), new Vector3(942.207f, 4.142f, 146.707f), new Vector3(943.673f, 4.142f, 146.1f) },
            // Hamlin - Greyshore town watch
            [("69a8c67e-a7e5-43de-bef2-4f3dbc1adfda", 840)] = new[] { new Vector3(908.192f, 4.101f, 129.82f), new Vector3(906.467f, 4.091f, 131.333f), new Vector3(908.093f, 4.022f, 131.333f) },
            // Hamlin - Greyshore evening watch
            [("69a8c67e-a7e5-43de-bef2-4f3dbc1adfda", 1140)] = new[] { new Vector3(932.611f, 4.1f, 138.878f), new Vector3(930.504f, 4.14f, 139.155f), new Vector3(931.94f, 4.142f, 137.518f) },
            // Leif - Greyshore hunting ground
            [("f40a8998-d07a-4bdc-914c-efcd1e52865f", 360)] = new[] { new Vector3(877.68f, 3.902f, 79.52f), new Vector3(876.372f, 4.022f, 78.366f), new Vector3(877.195f, 3.977f, 78.663f) },
            // Pascal - Greyshore inn
            [("6d057304-03da-4ace-bcdc-7240264f6a86", 720)] = new[] { new Vector3(941.12f, 4.142f, 146.43f), new Vector3(940.62f, 4.142f, 146.4f) },
            // Pascal - Greyshore woodland
            [("6d057304-03da-4ace-bcdc-7240264f6a86", 420)] = new[] { new Vector3(839.42f, 4.099f, 70.91f), new Vector3(838.28f, 4.241f, 69.91f), new Vector3(840.56f, 4.326f, 69.91f) },
            // Sybilla - Greyshore farm stores
            [("3000574f-d422-4c4f-82d1-16d37ba174aa", 540)] = new[] { new Vector3(970.5f, 4.033f, 137.5f), new Vector3(969.5f, 4.028f, 137.5f), new Vector3(971.5f, 4.042f, 136.5f) },
            // Ivar - Ashmire Inn
            [("b15af348-94bd-4ae7-be07-c2c231263bbf", 720)] = new[] { new Vector3(213.273f, 1.902f, -228.693f), new Vector3(211.727f, 1.902f, -228.693f), new Vector3(214.235f, 1.902f, -229.128f) },
            // Petra - Ashmire Inn
            [("e84a4f59-1626-40c8-95c6-7336be1d6a34", 720)] = new[] { new Vector3(213.75f, 1.902f, -228.95f), new Vector3(210.74f, 1.902f, -228.95f) },
            // Petra - Ashmire herb patch
            [("e84a4f59-1626-40c8-95c6-7336be1d6a34", 480)] = new[] { new Vector3(247.019f, -0.689f, -203.063f), new Vector3(249.161f, -0.175f, -201.457f), new Vector3(246.1f, -0.382f, -199.582f) },
            // Peppin - Ashmire ore field
            [("0522ce9f-0dd4-434f-b25d-83545584c4a3", 420)] = new[] { new Vector3(166.125f, -0.32f, -192.526f), new Vector3(164.263f, -0.353f, -193.798f), new Vector3(164.338f, -0.18f, -191.749f) },
            // Rogue - Ashmire southern trail
            [("45cf56bd-f42d-4434-a87e-d3e2ca7264b8", 360)] = new[] { new Vector3(180.599f, -0.029f, -263.363f), new Vector3(178.752f, -0.202f, -261.979f), new Vector3(180.6f, -0.164f, -261.438f) },
            // Finnian - Ashmire town watch
            [("75ca474d-202c-4021-8599-ec422a9317e4", 840)] = new[] { new Vector3(168.884f, -0.122f, -212.069f), new Vector3(167.42f, -0.171f, -212.263f), new Vector3(169.364f, -0.122f, -210.655f) },
            // Finnian - Ashmire evening watch
            [("75ca474d-202c-4021-8599-ec422a9317e4", 1140)] = new[] { new Vector3(246.372f, 0.022f, -234.798f), new Vector3(248.711f, 0.022f, -235.158f), new Vector3(247.302f, 0.022f, -235.971f) },
            // Wolf - Ashmire woodlot
            [("a9348c12-d8e5-4055-97fd-aaf919900880", 420)] = new[] { new Vector3(233.025f, -0.681f, -168.797f), new Vector3(232.84f, -0.898f, -170.893f), new Vector3(234.478f, -0.714f, -168.652f) },
            // Morwen - Morwen's shop
            [("0e2c84a3-ebda-441b-b852-f3a032b88938", 540)] = new[] { new Vector3(409.203f, 0.022f, -87.863f), new Vector3(410.842f, 0.022f, -87.858f), new Vector3(409.833f, 0.022f, -86.857f) },
            // Sigrid - Crimson Field Farms
            [("79f7ebea-9c04-4d0d-8a7b-88f1fd602714", 360)] = new[] { new Vector3(637.79f, 0.085f, -85.76f), new Vector3(636.65f, 0.074f, -87.834f), new Vector3(638.086f, 0.072f, -87.335f) },
            // Arne - Crimson windmill
            [("87766da9-cbb4-4289-8bb6-def98bc08e96", 480)] = new[] { new Vector3(669.462f, 0.052f, -77.419f), new Vector3(670.871f, 0.057f, -78.232f), new Vector3(668.649f, 0.057f, -78.828f) },
            // Jane - Crimson Field Farms
            [("7b9eff6c-741d-4bb4-8c1e-9676f66a41ea", 600)] = new[] { new Vector3(627.395f, 0.042f, -81.876f), new Vector3(628.783f, 0.067f, -80.067f), new Vector3(627.27f, 0.07f, -79.968f) },
            // Godfrey - Vinter's Vale vineyard
            [("daff7a20-9636-46c8-b75a-8166f808a0b5", 360)] = new[] { new Vector3(271.498f, 0.022f, 41.801f), new Vector3(270.089f, 0.022f, 40.988f), new Vector3(272.34f, 0.022f, 40.54f) },
            // Eloise - Vinter's Vale vineyard
            [("27ecbc6e-5e07-494c-9102-ddb5292a03de", 660)] = new[] { new Vector3(270.625f, 0.025f, 39.694f), new Vector3(270.45f, 0.022f, 41.989f), new Vector3(272.113f, 0.034f, 39.5f) },
            // Emeric - Vinter's Vale timber yard
            [("a028c61d-b34e-4094-87ea-56bbe8a66a60", 420)] = new[] { new Vector3(269.555f, 0.022f, 39.74f), new Vector3(272.845f, 0.022f, 41.64f), new Vector3(271.2f, 0.022f, 38.79f) },
            // Bran - Winery east watch
            [("4b5d6458-fc8b-4ddb-93ae-9742c0a03b66", 840)] = new[] { new Vector3(334.002f, 0.022f, 50.309f), new Vector3(334.598f, 0.022f, 52.531f), new Vector3(333.189f, 0.022f, 51.718f) },
            // Bran - Winery west watch
            [("4b5d6458-fc8b-4ddb-93ae-9742c0a03b66", 1140)] = new[] { new Vector3(246.702f, 0.022f, 46.179f), new Vector3(248.111f, 0.022f, 47.588f), new Vector3(245.889f, 0.022f, 47.588f) },
            // Richard - Forest hunting ground
            [("eb8008ec-11fd-4f4d-9ae2-0cfa59e747f2", 360)] = new[] { new Vector3(75.695f, 0.022f, 93.04f), new Vector3(77.183f, 0.022f, 92.92f), new Vector3(74.053f, 0.022f, 93.192f) },
            // Richard - Hunter's Hut
            [("eb8008ec-11fd-4f4d-9ae2-0cfa59e747f2", 840)] = new[] { new Vector3(17.3f, 0.022f, 77.088f), new Vector3(18.996f, 0.04f, 77.425f), new Vector3(16.1f, 0.022f, 78.0f) },
            // Baldwin - Foothills ore field
            [("812c2706-a95c-4ba9-a2fa-8690cdd4603e", 420)] = new[] { new Vector3(-76.5f, 0.023f, 235.5f), new Vector3(-77.5f, 0.024f, 237.5f), new Vector3(-75.5f, 0.173f, 234.5f) },
            // Hermy - Hermit's Hut woodlot
            [("5d11bf7a-5231-4ae6-9d81-a520840bf476", 480)] = new[] { new Vector3(-448.876f, 0.027f, 172.125f), new Vector3(-447.44f, 0.043f, 171.638f), new Vector3(-446.769f, 0.062f, 172.998f) },
            // Isolda - Thieves' End store
            [("3257765f-a2b5-492f-a38c-6d691c065qwe", 720)] = new[] { new Vector3(503.126f, 4.022f, 124.093f), new Vector3(503.126f, 4.022f, 122.507f), new Vector3(502.48f, 4.022f, 121.92f) },
            // Cedric - Camp stores
            [("8344e56d-74d7-4893-9d15-739eb647f0c3", 540)] = new[] { new Vector3(467.865f, 4.022f, 125.68f), new Vector3(469.436f, 4.022f, 127.44f), new Vector3(467.627f, 4.022f, 127.573f) },
            // Trea - Camp common area
            [("6c7e18d6-a6a0-43dc-b602-69ae34e96833", 660)] = new[] { new Vector3(467.654f, 4.022f, 121.554f), new Vector3(469.723f, 4.022f, 120.8f), new Vector3(469.208f, 4.022f, 122.801f) },
        };

        // Only the fallback reference changes. These outdoor roster heights
        // miss the local ground. Keep the original XZ and first attempt.
        static readonly Dictionary<(string, int), float> Ground = new Dictionary<(string, int), float> {
            [("ed8bee15-08c7-4895-b3c3-501a341034c9", 480)] = 2.582f, // Anne Greyshore herb patch
            [("e84a4f59-1626-40c8-95c6-7336be1d6a34", 480)] = -0.378f, // Petra Ashmire herb patch
            [("0522ce9f-0dd4-434f-b25d-83545584c4a3", 420)] = -0.239f, // Peppin Ashmire ore field
            [("45cf56bd-f42d-4434-a87e-d3e2ca7264b8", 360)] = -0.162f, // Rogue Ashmire southern trail
            [("75ca474d-202c-4021-8599-ec422a9317e4", 840)] = -0.174f, // Finnian Ashmire town watch
            [("75ca474d-202c-4021-8599-ec422a9317e4", 1140)] = 0.047f, // Finnian Ashmire evening watch
            [("a9348c12-d8e5-4055-97fd-aaf919900880", 420)] = -0.698f, // Wolf Ashmire woodlot
        };

        internal static Vector3[] For(WorkRoster.Shift shift) =>
            Posts.TryGetValue((shift.ResidentId, shift.Start), out var posts) ? posts : Array.Empty<Vector3>();

        internal static Vector3 Origin(WorkRoster.Shift shift)
        {
            // The first fallback anchors the rest at the farmhouse sacks instead
            // of ship storage, or at the iron deposit outside the miner's house.
            if ((shift.ResidentId == "3000574f-d422-4c4f-82d1-16d37ba174aa" && shift.Start == 540) ||
                (shift.ResidentId == "812c2706-a95c-4ba9-a2fa-8690cdd4603e" && shift.Start == 420))
                return For(shift)[0];

            return new Vector3(shift.X, Ground.TryGetValue((shift.ResidentId, shift.Start), out var y) ? y : shift.Y, shift.Z);
        }
    }
}
