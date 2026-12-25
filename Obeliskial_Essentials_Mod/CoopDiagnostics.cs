using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using static Obeliskial_Essentials.Essentials;

namespace Obeliskial_Essentials
{
    [HarmonyPatch]
    internal static class CoopDiagnostics
    {
        private sealed class Wait
        {
            internal readonly Stopwatch Timer = Stopwatch.StartNew();
            internal bool Reported;
        }

        private static readonly Dictionary<string, Wait> host = new();
        private static readonly Dictionary<string, Wait> client = new();
        internal static bool Multiplayer => GameManager.Instance != null && GameManager.Instance.IsMultiplayer();

        [HarmonyPrefix, HarmonyPatch(typeof(HeroSelectionManager), "StartCo")]
        private static void StartSelection()
        {
            if (!Multiplayer) return;
            Log?.LogInfo("[Coop] Hero selection started");
            // Repacked plugins can share both a GUID and a version. Compare the loaded modules.
            try
            {
                foreach (var plugin in Chainloader.PluginInfos.Values.OrderBy(p => p.Metadata.GUID, StringComparer.Ordinal))
                {
                    if (plugin.Instance == null) continue;
                    var module = plugin.Instance.GetType().Module;
                    Log?.LogInfo($"[Coop] {plugin.Metadata.GUID} {plugin.Metadata.Version} {plugin.Metadata.Name} build={module.ModuleVersionId}");
                }
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"[Coop] Could not list plugin builds: {ex.Message}");
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(HeroSelectionManager), "StartCoContinue")]
        private static void ContinueSelection()
        {
            if (Multiplayer) Log?.LogInfo("[Coop] Hero selection building portraits and DLC lists");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkManager), "SetWaitingSyncro")]
        private static void ClientWait(string key, bool status) => Track(client, "client", key, status);

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkManager), "AllPlayersReady")]
        private static void HostWait(string matchStatus, bool __result) => Track(host, "host", matchStatus, !__result);

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkManager), "AllPlayersHaveSkuList")]
        private static void HostDlc(bool __result) => Track(host, "host", "skuWait", !__result);

        private static void Track(Dictionary<string, Wait> waits, string side, string key, bool waiting)
        {
            if (string.IsNullOrEmpty(key) || !Multiplayer) return;
            if (waits.TryGetValue(key, out var wait))
            {
                if (waiting) return;
                waits.Remove(key);
                Log?.LogInfo($"[Coop] {side} ready {key} after {wait.Timer.ElapsedMilliseconds} ms");
            }
            else if (waiting)
            {
                waits.Add(key, new Wait());
                Log?.LogInfo($"[Coop] {side} waiting {key}");
            }
            else if (side == "host")
                Log?.LogInfo($"[Coop] host ready {key} immediately");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkManager), "Update")]
        private static void CheckWaits(NetworkManager __instance)
        {
            if (host.Count > 0) Check(__instance, host, "host");
            if (client.Count > 0) Check(__instance, client, "client");
        }

        private static void Check(NetworkManager net, Dictionary<string, Wait> waits, string side)
        {
            foreach (var pair in waits)
            {
                var wait = pair.Value;
                if (wait.Reported || wait.Timer.ElapsedMilliseconds < 20000) continue;
                wait.Reported = true;
                string detail = "";
                if (pair.Key == "skuWait") detail = $" DLC lists={net.PlayerSkuList?.Count ?? 0}";
                else if (net.PlayerStatusReady != null && net.PlayerStatusReady.TryGetValue(pair.Key, out var ready) && ready != null)
                    detail = $" ready={ready.Values.Count(value => value)}";
                Log?.LogWarning($"[Coop] {side} still waiting {pair.Key} after 20s, players={net.GetNumPlayers()}{detail}");
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkManager), "ClearSyncro")]
        private static void ClearClient() => client.Clear();

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkManager), "ClearPlayerStatus")]
        private static void ClearHost() => host.Clear();

        [HarmonyPrefix, HarmonyPatch(typeof(NetworkManager), "OnLeftRoom")]
        private static void LeftRoom() => Leave("OnLeftRoom");

        [HarmonyPrefix, HarmonyPatch(typeof(NetworkManager), "OnDisconnected")]
        private static void Disconnected(Photon.Realtime.DisconnectCause cause) => Leave($"OnDisconnected {cause}");

        private static void Leave(string reason)
        {
            if (Multiplayer || host.Count + client.Count > 0) Log?.LogInfo($"[Coop] {reason}");
            host.Clear();
            client.Clear();
            turn.Reset();
        }

        private static readonly Stopwatch turn = new();
        private static int events, actions;
        private static string lastEvent;

        [HarmonyPostfix, HarmonyPatch(typeof(MatchManager), "Update")]
        private static void CheckTurn(MatchManager __instance, List<string> ___eventList, Queue<Action> ___ctQueue, bool ___waitingKill)
        {
            int eventCount = ___eventList?.Count ?? 0;
            int actionCount = ___ctQueue?.Count ?? 0;
            if (!__instance.IsBeginTournPhase || eventCount + actionCount == 0 || ___waitingKill ||
                __instance.waitingDeathScreen || __instance.waitingTutorial || __instance.WaitingForActionScreen() || !Multiplayer)
            {
                turn.Reset();
                return;
            }
            string tail = eventCount == 0 ? "" : ___eventList[eventCount - 1];
            if (turn.ElapsedTicks == 0 || events != eventCount || actions != actionCount || lastEvent != tail)
            {
                events = eventCount;
                actions = actionCount;
                lastEvent = tail;
                turn.Restart();
            }
            else if (turn.IsRunning && turn.ElapsedMilliseconds >= 12000)
            {
                turn.Stop();
                Log?.LogWarning($"[Coop] BeginTurn unchanged for 12s, events={events} last={lastEvent} actions={actions}");
            }
        }
    }

    [HarmonyPatch]
    internal static class CoopSelectionDiagnostics
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[] { "StartCo", "StartCoContinue" })
                yield return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(HeroSelectionManager), name));
        }

        [HarmonyFinalizer]
        private static void SelectionStep(MethodBase __originalMethod, bool __result, Exception __exception)
        {
            if ((__result && __exception == null) || !CoopDiagnostics.Multiplayer) return;
            string step = __originalMethod.DeclaringType.Name;
            if (__exception != null) Log?.LogError($"[Coop] Hero selection {step} failed: {__exception}");
            else Log?.LogInfo($"[Coop] Hero selection {step} finished");
        }
    }

    [HarmonyPatch]
    internal static class CoopEventDiagnostics
    {
        // Nested dispatch can propagate a single exception through several of these methods.
        private static WeakReference<Exception> lastError;

        [HarmonyFinalizer, HarmonyPatch(typeof(Trait), "DoTrait")]
        private static void TraitError(Exception __exception, Character _character, Enums.EventActivation _theEvent, string _trait)
            => Report(__exception, _character, _theEvent, "Trait.DoTrait", _trait);

        [HarmonyFinalizer, HarmonyPatch(typeof(Item), "DoItem")]
        private static void ItemError(Exception __exception, Character _character, Enums.EventActivation _theEvent, string _item)
            => Report(__exception, _character, _theEvent, "Item.DoItem", _item);

        [HarmonyFinalizer, HarmonyPatch(typeof(Item), "DoItemData")]
        private static void ItemDataError(Exception __exception, Character character, Enums.EventActivation theEvent, string itemName)
            => Report(__exception, character, theEvent, "Item.DoItemData", itemName);

        [HarmonyFinalizer, HarmonyPatch(typeof(Character), "SetEvent")]
        private static void EventError(Exception __exception, Character __instance, Enums.EventActivation theEvent)
            => Report(__exception, __instance, theEvent, "Character.SetEvent", null);

        [HarmonyFinalizer, HarmonyPatch(typeof(Character), "ActivateTrait")]
        private static void ActivateTraitError(Exception __exception, Character __instance, Enums.EventActivation theEvent)
            => Report(__exception, __instance, theEvent, "Character.ActivateTrait", null);

        [HarmonyFinalizer, HarmonyPatch(typeof(Character), "ActivateItem")]
        private static void ActivateItemError(Exception __exception, Character __instance, Enums.EventActivation theEvent)
            => Report(__exception, __instance, theEvent, "Character.ActivateItem", null);

        [HarmonyFinalizer, HarmonyPatch(typeof(Character), "FinishSetEvent")]
        private static void FinishError(Exception __exception, Character __instance, Enums.EventActivation theEvent)
            => Report(__exception, __instance, theEvent, "Character.FinishSetEvent", null);

        private static void Report(Exception error, Character character, Enums.EventActivation activation, string source, string id)
        {
            if (error == null || !CoopDiagnostics.Multiplayer) return;
            if (lastError != null && lastError.TryGetTarget(out var previous) && previous == error) return;
            lastError = new WeakReference<Exception>(error);
            Log?.LogError($"[Coop] {source} {id} event={activation} character={character?.SubclassName ?? character?.Id}: {error}");
        }
    }
}
