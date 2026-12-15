using System;
using System.Collections;
using HarmonyLib;
using Lowscope.Saving;
using Lowscope.Saving.Components;
using TMPro;
using UnityEngine;
using _Mirthwood.Scripts.Demo.Items;
using _Mirthwood.Scripts.Demo.Menus;
using _Mirthwood.Scripts.Demo.OnlineMultiplayer;
using _Mirthwood.Scripts.Runtime.Demo.Triggers;

namespace Mirthwood.Echoes
{
    [HarmonyPatch]
    internal static class ShopRegister
    {
        // TradeMenuController is a singleton. A session belongs to one opening of it.
        sealed class Session
        {
            internal TradeContextMenu Register;
            internal string Id;
            internal Inventory Chest;
            internal Inventory Player;
            internal TradeMenuController Menu;
            internal readonly ShopHours Hours = new ShopHours();
        }

        static Session current;
        static bool installed;

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            harmony.CreateClassProcessor(typeof(ShopRegister)).Patch();
            installed = true;
        }

        static bool SinglePlayer => installed && !MultiplayerSession.IsConnected && InputDevicesManager.Instance &&
            InputDevicesManager.Instance.playerMode == PlayerMode.single;

        static string Identity(Component counter) =>
            counter.GetComponent<Saveable>()?.SaveIdentification;

        // The module does not link Unity.Localization. Read the game's selected locale
        // rather than the OS language, including when the player changes it in Options.
        static readonly System.Reflection.PropertyInfo SelectedLocale =
            Type.GetType("UnityEngine.Localization.Settings.LocalizationSettings, Unity.Localization")
                ?.GetProperty("SelectedLocale");

        static (string open, string closed, string unattended, string ended) Labels()
        {
            var locale = SelectedLocale?.GetValue(null);
            var id = locale?.GetType().GetProperty("Identifier")?.GetValue(locale);
            var code = id?.GetType().GetProperty("Code")?.GetValue(id) as string;
            switch (code?.ToLowerInvariant())
            {
                case "de": return ("Geöffnet", "Geschlossen", "Niemand im Dienst", "Handel beendet");
                case "es": return ("Abierto", "Cerrado", "Sin personal", "Fin del intercambio");
                case "fr": return ("Ouvert", "Fermé", "Personne au comptoir", "Échange terminé");
                case "it": return ("Aperto", "Chiuso", "Nessuno al banco", "Scambio concluso");
                case "ja": return ("営業中", "営業時間外", "店員不在", "取引が終了しました");
                case "ko": return ("영업 중", "영업 종료", "직원 부재", "거래가 종료되었습니다");
                case "pl": return ("Otwarte", "Zamknięte", "Brak obsługi", "Handel zakończony");
                case "pt": return ("Aberto", "Fechado", "Sem atendimento", "Negociação encerrada");
                case "ru": return ("Открыто", "Закрыто", "Нет продавца", "Торговля завершена");
                case "zh": return ("营业中", "已打烊", "店员不在", "交易已结束");
                case "zh-tw": return ("營業中", "已打烊", "店員不在", "交易已結束");
                default: return ("Open", "Closed", "No one serving", "Trading has ended");
            }
        }

        static string DisplayHours(string status)
        {
            if (string.IsNullOrEmpty(status)) return "";
            int split = status.LastIndexOf(" · ", StringComparison.Ordinal);
            if (split < 0) return status;
            var labels = Labels();
            string hours = status.Substring(0, split + 3);
            switch (status.Substring(split + 3))
            {
                case "Open": return hours + labels.open;
                case "Closed": return hours + labels.closed;
                case "No one serving": return hours + labels.unattended;
                default: return status;
            }
        }

        static bool Governed(Component counter, out bool open, out string status)
        {
            open = false;
            status = null;
            if (!counter || !SinglePlayer) return false;
            string id = Identity(counter);
            return !string.IsNullOrEmpty(id) &&
                ResidentSchedule.TryShop(id, counter.transform.position, out open, out status);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ContextOptionPool), "SetupOption")]
        static void ShowHours(GameObject __0, IContextMenu.Option __1)
        {
            if (!(__1?.Callback?.Target is TradeContextMenu counter) ||
                !Governed(counter, out _, out string status)) return;

            var label = __0.transform.Find("Action Label/Action Text")?.GetComponent<TextMeshProUGUI>();
            // Returning the pooled option deactivates its children and stops this coroutine.
            if (label) label.StartCoroutine(RefreshLabel(label, __1, counter, status));
        }

        static IEnumerator RefreshLabel(TextMeshProUGUI label, IContextMenu.Option option,
            TradeContextMenu counter, string status)
        {
            var delay = new WaitForSecondsRealtime(0.2f);
            do
            {
                string text = option.NameLocalized + "\n<size=85%>" + DisplayHours(status) + "</size>";
                if (label.text != text) label.text = text;
                yield return delay;
            } while (Governed(counter, out _, out status));
            label.text = option.NameLocalized;
        }

        // Conditional counters evaluate their own quest/morality refusal before calling this base method.
        [HarmonyPrefix, HarmonyPatch(typeof(TradeContextMenu), "OnUse")]
        static bool BeforeOpen(TradeContextMenu __instance, int __0, Inventory ___tradeInventory,
            out Session __state)
        {
            __state = null;
            if (!Governed(__instance, out bool open, out _)) return true;
            if (!open || __0 != 1 || !__instance.isActiveAndEnabled || TradeMenuController.IsOpen() ||
                !___tradeInventory || ___tradeInventory.gameObject != __instance.gameObject) return false;

            var store = __instance.GetComponent<StoreFrontManager>();
            var player = InputDevicesManager.Instance.GetPlayerCharacterController(__0);
            if (!store || store.StoreInventory != ___tradeInventory || !player || !player.inventory) return false;
            __state = new Session {
                Register = __instance, Id = Identity(__instance), Chest = ___tradeInventory,
                Player = player.inventory
            };
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TradeContextMenu), "OnUse")]
        static void AfterOpen(Session __state)
        {
            if (__state == null || !TradeMenuController.IsOpen()) return;
            current?.Hours.Close();
            current = __state;
            current.Menu = TradeMenuController.Instance;
            current.Hours.Show(current.Menu, current.Id);
            current.Menu.StartCoroutine(Watch(current));
        }

        static bool Available(Session session)
        {
            if (!SinglePlayer || !session.Menu || !session.Menu.isActiveAndEnabled ||
                !session.Register || !session.Register.isActiveAndEnabled ||
                !session.Chest || !session.Player || session.Menu != TradeMenuController.Instance ||
                session.Menu.playerIndex != 1 || session.Menu.inventoryPlayer != session.Player ||
                session.Menu.inventoryMerchant != session.Chest || Identity(session.Register) != session.Id)
                return false;
            var player = InputDevicesManager.Instance.GetPlayerCharacterController(1);
            var store = session.Register.GetComponent<StoreFrontManager>();
            return player && player.inventory == session.Player && store && store.StoreInventory == session.Chest &&
                ResidentSchedule.TryShop(session.Id, session.Register.transform.position, out bool open, out _) && open;
        }

        static IEnumerator Watch(Session session)
        {
            var delay = new WaitForSecondsRealtime(0.2f);
            while (session == current)
            {
                yield return delay;
                if (session == current && !Available(session)) End(session.Menu);
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(TradeMenuController), "OnTradeButtonClick")]
        static bool BeforeSubmit(TradeMenuController __instance)
        {
            // The stock click handler rechecks CanTradeItem and completes the entire transfer.
            if (current == null)
            {
                if (!Governed(__instance.inventoryMerchant, out _, out _)) return true;
            }
            else if (__instance == current.Menu && Available(current)) return true;

            End(__instance);
            return false;
        }

        static void End(TradeMenuController menu)
        {
            if (!menu || menu != TradeMenuController.Instance || !TradeMenuController.IsOpen()) return;
            SimpleMenu<TradeMenuController>.Hide();
            HintTrigger.TriggerHint(new HintTrigger.HintData { Text = Labels().ended, Duration = 2f });
        }

        [HarmonyPrefix, HarmonyPatch(typeof(TradeMenuController), "OnDisable")]
        static void Closed(TradeMenuController __instance)
        {
            if (current == null || current.Menu != __instance) return;
            current.Hours.Close();
            current = null;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(SaveMaster), nameof(SaveMaster.SyncLoad))]
        static void Loading()
        {
            if (current == null) return;
            current.Hours.Close();
            current.Register = null;
            End(current.Menu);
        }
    }
}
