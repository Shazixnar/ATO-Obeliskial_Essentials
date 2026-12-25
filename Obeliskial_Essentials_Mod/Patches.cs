using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using System.Linq;
using HarmonyLib;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Obeliskial_Essentials.Essentials;
using TMPro;
using System.Collections;
using System;
using static UnityEngine.Object;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using System.Threading.Tasks;
using Cards;

/*
FULL LIST OF ATO CLASSES->METHODS THAT ARE PATCHED:
    MainMenuManager
        Start
    Globals
        CreateGameContent
*/

namespace Obeliskial_Essentials
{
    // The game owns scene readiness, save restoration and the network protocol.
    // Adjust only the shared row length used for allocation and portrait iteration.
    [HarmonyPatch]
    internal static class HeroSelectionSlots
    {
        [HarmonyTargetMethod]
        private static MethodBase TargetMethod()
        {
            return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(HeroSelectionManager), "StartCoContinue"));
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var showDrag = AccessTools.Method(typeof(HeroSelectionManager), "ShowDrag");
            int drag = code.FindIndex(instruction => instruction.Calls(showDrag));
            // After ShowDrag the game initializes row length and then the five rows.
            // Options may already have replaced the length constant with SlotCount().
            if (drag < 0 || drag + 3 >= code.Count || !code[drag + 3].LoadsConstant(5)
                || !(code[drag + 1].LoadsConstant(9) || code[drag + 1].operand is MethodInfo { Name: "SlotCount" }))
            {
                Log?.LogWarning("Hero selection layout changed. Could not expand hero slots.");
                return code;
            }
            code.Insert(drag + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(HeroSelectionSlots), nameof(ArrangeRows))));
            return code;
        }

        private static int ArrangeRows(int slots)
        {
            var rows = Globals.Instance.SubClass.Values
                .Where(hero => hero != null && hero.MainCharacter)
                .GroupBy(hero => hero.IsMultiClass() ? Enums.HeroClass.None : hero.HeroClass);
            foreach (var row in rows)
            {
                int index = 0;
                // Players can use different languages or install different translation packs.
                foreach (var hero in row.OrderBy(h => h.SourceCharacterName, StringComparer.OrdinalIgnoreCase)
                                        .ThenBy(h => h.Id, StringComparer.Ordinal))
                    hero.OrderInList = index++;
                slots = Math.Max(slots, index);
            }
            return slots;
        }
    }

    [HarmonyPatch]
    internal class Patches
    {
        public static Dictionary<string, NodeData> medsNodeDataSourceGlobal = new();
        public static Dictionary<string, CardRealtimeData> medsCardsSourceGlobal = new();
        public static bool medsExportNode = false;

        public static void ExportAllData()
        {
            DataTextConvert.ExportAllData();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Globals), "CreateGameContentRoutine")]
        [HarmonyPriority(Priority.First)]

        public static void CreateGameContentRoutinePostfix(ref IEnumerator __result)
        {
            __result = RunAfter(__result, CreateGameContentPostfix);

        }


        private static void CreateGameContentPostfix()
        {
            LogDebug("Essentials CreateGameContent Postfix");
            // set up for Drop-Only Items, All The Pets
            Dictionary<string, CardRealtimeData> medsCardsSource = Traverse.Create(Globals.Instance).Field("_Cards").GetValue<Dictionary<string, CardRealtimeData>>();
            medsCardsSourceGlobal = medsCardsSource;
            foreach (string cardID in medsCardsSource.Keys)
            {
                CardRealtimeData card = medsCardsSource[cardID];
                if (card.CardType == Enums.CardType.Pet && card.Item != null && (card.Item.QuestItem || card.ShowInTome))
                    if (!medsAllThePetsCards.Contains(cardID))
                        medsAllThePetsCards.Add(cardID);
                if (card.CardClass == Enums.CardClass.Item && card.CardType != Enums.CardType.Pet && card.Item != null && card.Item.DropOnly)
                    if (!medsDropOnlyItems.Contains(card.Item.Id))
                        medsDropOnlyItems.Add(card.Item.Id);
            }
            medsBasicCardListByType = Globals.Instance.CardListByType;
            medsBasicCardListByClass = Globals.Instance.CardListByClass;
            medsBasicCardListNotUpgraded = Globals.Instance.CardListNotUpgraded;
            medsBasicCardListNotUpgradedByClass = Globals.Instance.CardListNotUpgradedByClass;
            medsBasicCardListByClassType = Globals.Instance.CardListByClassType;
            medsBasicCardItemByType = Globals.Instance.CardItemByType;

            LogDebug("Finished setting MedsCards");

            // export content
            if (medsExportJSON.Value)
            {
                ExportAllData();
            }
            UniverseLib.Universe.Init(1f, ProfileEditor.Init, Essentials.LogHandler, new()
            {
                Disable_EventSystem_Override = false, // or null
                Force_Unlock_Mouse = true, // or null
                Unhollowed_Modules_Folder = null
            });
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Texts), "GetText")]
        public static void GetTextPostfix(string _id, ref string __result, Dictionary<string, Dictionary<string, string>> ___TextStrings, string _type = "")
        {
            if (__result.IsNullOrWhiteSpace() && medsTexts.ContainsKey(_id))
                __result = medsTexts[_id];
            if (__result.IsNullOrWhiteSpace())
                __result = ___TextStrings["en"].TryGetValue(_id, out string value) ? value : "";
            return;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(InputController), "DoKeyBinding")]
        public static bool DoKeyBindingPrefix(ref InputAction.CallbackContext _context)
        {
            if (Keyboard.current != null)
            {
                if (_context.control == Keyboard.current[Key.F1])
                {
                    ObeliskialUI.ShowUI = !ObeliskialUI.ShowUI;
                    return false;
                }
                else if (_context.control == Keyboard.current[Key.F2])
                {
                    ChangeUIState();
                    return false;
                }
            }
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AtOManager), "NodeScore")]
        public static void NodeScorePrefix()
        {
            /*__instance is really just used for score checking on the dev side, so I'm commenting it out :)

            Hero[] medsTeamAtO = Traverse.Create(AtOManager.Instance).Field("teamAtO").GetValue<Hero[]>();
            int medsMapVisitedNodesTMP = Traverse.Create(AtOManager.Instance).Field("mapVisitedNodesTMP").GetValue<int>();
            List<string> medsMapVisitedNodes = Traverse.Create(AtOManager.Instance).Field("mapVisitedNodes").GetValue<List<string>>();
            int medsCombatExpertise = Traverse.Create(AtOManager.Instance).Field("combatExpertise").GetValue<int>();
            int medsCombatExpertiseTMP = Traverse.Create(AtOManager.Instance).Field("combatExpertiseTMP").GetValue<int>();
            int medsExperienceGainedTMP = Traverse.Create(AtOManager.Instance).Field("experienceGainedTMP").GetValue<int>();
            int medsTotalDeathsTMP = Traverse.Create(AtOManager.Instance).Field("totalDeathsTMP").GetValue<int>();
            int medsBossesKilled = Traverse.Create(AtOManager.Instance).Field("bossesKilled").GetValue<int>();
            int medsBossesKilledTMP = Traverse.Create(AtOManager.Instance).Field("bossesKilledTMP").GetValue<int>();
            int medsCorruptionCommonCompleted = Traverse.Create(AtOManager.Instance).Field("corruptionCommonCompleted").GetValue<int>();
            int medsCorruptionCommonCompletedTMP = Traverse.Create(AtOManager.Instance).Field("corruptionCommonCompletedTMP").GetValue<int>();
            int medsCorruptionUncommonCompleted = Traverse.Create(AtOManager.Instance).Field("corruptionUncommonCompleted").GetValue<int>();
            int medsCorruptionUncommonCompletedTMP = Traverse.Create(AtOManager.Instance).Field("corruptionUncommonCompletedTMP").GetValue<int>();
            int medsCorruptionRareCompleted = Traverse.Create(AtOManager.Instance).Field("corruptionRareCompleted").GetValue<int>();
            int medsCorruptionRareCompletedTMP = Traverse.Create(AtOManager.Instance).Field("corruptionRareCompletedTMP").GetValue<int>();
            int medsCorruptionEpicCompleted = Traverse.Create(AtOManager.Instance).Field("corruptionEpicCompleted").GetValue<int>();
            int medsCorruptionEpicCompletedTMP = Traverse.Create(AtOManager.Instance).Field("corruptionEpicCompletedTMP").GetValue<int>();

            if (medsTeamAtO == null)
                return;
            bool flag = medsMapVisitedNodesTMP == 0;
            int num1 = 0;
            for (int index = 0; index < medsMapVisitedNodes.Count; ++index)
            {
                if (Globals.Instance.GetNodeData(medsMapVisitedNodes[index]) != null && Globals.Instance.GetNodeData(medsMapVisitedNodes[index]).NodeZone != null && !Globals.Instance.GetNodeData(medsMapVisitedNodes[index]).NodeZone.DisableExperienceOn__instanceZone)
                    ++num1;
            }
            int num2 = num1 - medsMapVisitedNodesTMP;
            if (!GameManager.Instance.IsObeliskChallenge())
            {
                if (num1 < 2)
                {
                    medsMapVisitedNodesTMP = 0;
                    num2 = 0;
                }
                else
                {
                    if (medsMapVisitedNodesTMP == 0)
                        num2 -= 2;
                    medsMapVisitedNodesTMP = num1;
                }
            }
            else if (num1 < 1)
            {
                medsMapVisitedNodesTMP = 0;
                num2 = 0;
            }
            else
            {
                if (medsMapVisitedNodesTMP == 0)
                    --num2;
                medsMapVisitedNodesTMP = num1;
            }
            int num3 = num2 * 36;
            int num4 = medsCombatExpertise - medsCombatExpertiseTMP;
            medsCombatExpertiseTMP = medsCombatExpertise;
            int num5 = num4;
            if (num5 < 0)
                num5 = 0;
            int num6 = num5 * 13;
            int num7 = 0;
            int num8 = 0;
            if (medsTeamAtO != null)
            {
                for (int index = 0; index < medsTeamAtO.Length; ++index)
                {
                    num7 += medsTeamAtO[index].Experience;
                    num8 += medsTeamAtO[index].TotalDeaths;
                }
            }
            int num9 = num7 - medsExperienceGainedTMP;
            medsExperienceGainedTMP = num7;
            int num10 = Functions.FuncRoundToInt((float)num9 * 0.5f);
            int num11 = num8 - medsTotalDeathsTMP;
            medsTotalDeathsTMP = num8;
            int num12 = -num11 * 100;
            int num13 = medsBossesKilled - medsBossesKilledTMP;
            medsBossesKilledTMP = medsBossesKilled;
            int num14 = num13 * 80;
            int num15 = medsCorruptionCommonCompleted - medsCorruptionCommonCompletedTMP;
            medsCorruptionCommonCompletedTMP = medsCorruptionCommonCompleted;
            int num16 = medsCorruptionUncommonCompleted - medsCorruptionUncommonCompletedTMP;
            medsCorruptionUncommonCompletedTMP = medsCorruptionUncommonCompleted;
            int num17 = medsCorruptionRareCompleted - medsCorruptionRareCompletedTMP;
            medsCorruptionRareCompletedTMP = medsCorruptionRareCompleted;
            int num18 = medsCorruptionEpicCompleted - medsCorruptionEpicCompletedTMP;
            medsCorruptionEpicCompletedTMP = medsCorruptionEpicCompleted;
            int num19 = num15 * 40 + num16 * 80 + num17 * 130 + num18 * 200;
            int num20 = num3 + num6 + num12 + num10 + num14 + num19;
            Plugin.Log.LogDebug("num1: " + num1);
            Plugin.Log.LogDebug("num2: " + num2);
            Plugin.Log.LogDebug("num3: " + num3);
            Plugin.Log.LogDebug("num4: " + num4);
            Plugin.Log.LogDebug("num5: " + num5);
            Plugin.Log.LogDebug("num6: " + num6);
            Plugin.Log.LogDebug("num7: " + num7);
            Plugin.Log.LogDebug("num8: " + num8);
            Plugin.Log.LogDebug("num9: " + num9);
            Plugin.Log.LogDebug("num10: " + num10);
            Plugin.Log.LogDebug("num11: " + num11);
            Plugin.Log.LogDebug("num12: " + num12);
            Plugin.Log.LogDebug("num13: " + num13);
            Plugin.Log.LogDebug("num14: " + num14);
            Plugin.Log.LogDebug("num15: " + num15);
            Plugin.Log.LogDebug("num16: " + num16);
            Plugin.Log.LogDebug("num17: " + num17);
            Plugin.Log.LogDebug("num18: " + num18);
            Plugin.Log.LogDebug("num19: " + num19);
            Plugin.Log.LogDebug("num20: " + num20);*/
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AtOManager), "CalculateScore")]
        public static void CalculateScorePrefix(bool _calculateMadnessMultiplier, int _auxValue)
        {
            /*int medsTotalScoreTMP = Traverse.Create(AtOManager.Instance).Field("totalScoreTMP").GetValue<int>();
            Log.LogDebug("_CMM: " + _calculateMadnessMultiplier);
            Log.LogDebug("_aux: " + _auxValue);
            Log.LogDebug("totalScoreTMP: " + medsTotalScoreTMP);
            medsTotalScoreTMP += Functions.FuncRoundToInt((float)(medsTotalScoreTMP * Functions.GetMadnessScoreMultiplier(AtOManager.Instance.GetMadnessDifficulty(), !GameManager.Instance.IsObeliskChallenge()) / 100));
            Log.LogDebug("score: " + medsTotalScoreTMP);*/
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TomeManager), "SelectTomeCards")]
        public static bool SelectTomeCardsPrefix(ref TomeManager __instance, int index = -1, bool absolute = false)
        {
            int medsActiveTomeCards = Traverse.Create(__instance).Field("activeTomeCards").GetValue<int>();
            int medsPageAct = Traverse.Create(__instance).Field("pageAct").GetValue<int>();
            int medsPageOld = Traverse.Create(__instance).Field("pageOld").GetValue<int>();
            int medsPageMax = Traverse.Create(__instance).Field("pageMax").GetValue<int>();
            int medsNumCards = Traverse.Create(__instance).Field("numCards").GetValue<int>();
            string medsSearchTerm = Traverse.Create(__instance).Field("searchTerm").GetValue<string>();
            List<string> medsCardList = new();
            if (index == medsActiveTomeCards && !absolute)
                return false;
            medsActiveTomeCards = index;
            Traverse.Create(__instance).Field("activeTomeCards").SetValue(medsActiveTomeCards);
            List<string> stringList = new List<string>();
            switch (index)
            {
                case -1:
                    stringList = Globals.Instance.CardListNotUpgraded;
                    break;
                case 0:
                    stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Warrior];
                    break;
                case 1:
                    stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Mage];
                    break;
                case 2:
                    stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Healer];
                    break;
                case 3:
                    stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Scout];
                    break;
                default:
                    if (index == 4 && GameManager.Instance.GetDeveloperMode())
                    {
                        stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Monster];
                        break;
                    }
                    switch (index)
                    {
                        case 5:
                            stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Boon];
                            break;
                        case 6:
                            stringList = Globals.Instance.CardListNotUpgradedByClass[Enums.CardClass.Injury];
                            break;
                        case 7:
                            stringList = Globals.Instance.CardItemByType[Enums.CardType.Weapon];
                            break;
                        case 8:
                            stringList = Globals.Instance.CardItemByType[Enums.CardType.Armor];
                            break;
                        case 9:
                            stringList = Globals.Instance.CardItemByType[Enums.CardType.Jewelry];
                            break;
                        case 10:
                            stringList = Globals.Instance.CardItemByType[Enums.CardType.Accesory];
                            break;
                        case 11:
                            stringList = Globals.Instance.CardItemByType[Enums.CardType.Pet];
                            break;
                        case 22:
                            stringList = Globals.Instance.CardListByType[Enums.CardType.Enchantment];
                            break;
                    }
                    break;
            }
            for (int index1 = 0; index1 < stringList.Count; ++index1)
            {
                CardRealtimeData cardData = Globals.Instance.GetCardData(stringList[index1], false);
                if (!(cardData != null) || cardData.ShowInTome)
                {
                    if (medsSearchTerm.Trim() != "")
                    {
                        if (index != 22 || cardData.CardClass != Enums.CardClass.Monster)
                        {
                            if (Globals.Instance.IsInSearch(medsSearchTerm, stringList[index1]))
                                medsCardList.Add(stringList[index1]);
                            if (cardData != null && index != 22)
                            {
                                if (cardData.UpgradesTo1 != "" && Globals.Instance.IsInSearch(medsSearchTerm, cardData.UpgradesTo1))
                                    medsCardList.Add(cardData.UpgradesTo1);
                                if (cardData.UpgradesTo2 != "" && Globals.Instance.IsInSearch(medsSearchTerm, cardData.UpgradesTo2))
                                    medsCardList.Add(cardData.UpgradesTo2);
                                if (cardData.UpgradesToRare != null && Globals.Instance.IsInSearch(medsSearchTerm, cardData.UpgradesToRare.Id))
                                    medsCardList.Add(cardData.UpgradesToRare.Id);
                            }
                        }
                    }
                    else if (index != 22 || cardData.CardUpgraded == Enums.CardUpgraded.No && cardData.CardClass != Enums.CardClass.Monster)
                        medsCardList.Add(stringList[index1]);
                }
            }
            //__instance.cardList.Sort(); // cards now sorted during CreateGameContent->CreateCardClones
            medsPageOld = medsPageAct = 0;
            medsPageMax = Mathf.CeilToInt((float)medsCardList.Count / (float)medsNumCards);

            Traverse.Create(__instance).Field("pageAct").SetValue(medsPageAct);
            Traverse.Create(__instance).Field("pageOld").SetValue(medsPageOld);
            Traverse.Create(__instance).Field("pageMax").SetValue(medsPageMax);
            Traverse.Create(__instance).Field("cardList").SetValue(medsCardList);

            //__instance.RedoPageNumbers();
            __instance.GetType().GetMethod("RedoPageNumbers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(__instance, new object[] { });

            //__instance.ActivateDeactivateButtons(index);
            __instance.GetType().GetMethod("ActivateDeactivateButtons", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(__instance, new object[] { index });

            __instance.SetPage(1, true);
            return false; // do not run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "DrawArrow")]
        public static bool DrawArrowPrefix(ref MapManager __instance, Node _nodeSource, Node _nodeDestination)
        {
            if (!(_nodeSource.gameObject.activeSelf && _nodeDestination.gameObject.activeSelf))
                return false; // do not run original method if either node is not visible
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MainMenuManager), "SetMenuCurrentProfile")]
        public static void SetMenuCurrentProfilePostfix()
        {
            MainMenuManager.Instance.profileMenuText.text += $" (Obeliskial)";
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Globals), "GetWeeklyData")]
        public static void GetWeeklyDataPrefix(ref int _week)
        {
            if (medsForceWeekly != 0)
                _week = medsForceWeekly;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotHeroChar), "OnMouseUp")]
        public static bool BotHeroCharClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonCardback), "OnMouseUp")]
        public static bool BotonCardbackClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonEndTurn), "OnMouseUp")]
        public static bool BotonEndTurnClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonFilter), "OnMouseUp")]
        public static bool BotonFilterClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonGeneric), "OnMouseUp")]
        public static bool BotonGenericClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonMenuGameMode), "OnMouseUp")]
        public static bool BotonMenuGameModeClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonRollover), "OnMouseUp")]
        public static bool BotonRolloverClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonScore), "OnMouseUp")]
        public static bool BotonScoreClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonSkin), "OnMouseUp")]
        public static bool BotonSkinClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BotonSupply), "OnMouseUp")]
        public static bool BotonSupplyClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(botTownUpgrades), "OnMouseUp")]
        public static bool botTownUpgradesClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BoxPlayer), "OnMouseUp")]
        public static bool BoxPlayerClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardCraftSelectorEnergy), "OnMouseUp")]
        public static bool CardCraftSelectorEnergyClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardCraftSelectorRarity), "OnMouseUp")]
        public static bool CardCraftSelectorRarityClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardItem), "OnMouseUp")]
        public static bool CardItemClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardVertical), "OnMouseUp")]
        public static bool CardVerticalClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CharacterGOItem), "OnMouseUp")]
        public static bool CharacterGOItemClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CharacterItem), "fOnMouseUp")]
        public static bool CharacterItemClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CharacterLoot), "OnMouseUp")]
        public static bool CharacterLootClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CharPopupClose), "OnMouseUp")]
        public static bool CharPopupCloseClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(CombatTarget), "OnMouseUp")]
        public static bool CombatTargetClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(DeckInHero), "OnMouseUp")]
        public static bool DeckInHeroClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(DeckPile), "OnMouseUp")]
        public static bool DeckPileClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(EmoteManager), "OnMouseUp")]
        public static bool EmoteManagerClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(HeroSelection), "OnMouseUp")]
        public static bool HeroSelectionClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(InitiativePortrait), "OnMouseUp")]
        public static bool InitiativePortraitClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(ItemCombatIcon), "fOnMouseUp")]
        public static bool ItemCombatIconClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Node), "OnMouseUp")]
        public static bool NodeClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(OverCharacter), "OnMouseUp")]
        public static bool OverCharacterClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(PerkChallengeItem), "OnMouseUp")]
        public static bool PerkChallengeItemClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(PerkColumnItem), "OnMouseUp")]
        public static bool PerkColumnItemClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(PerkNode), "OnMouseUp")]
        public static bool PerkNodeClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(RandomHeroSelector), "OnMouseUp")]
        public static bool RandomHeroSelectorClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Reply), "OnMouseUp")]
        public static bool ReplyClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TomeButton), "OnMouseUp")]
        public static bool TomeButtonClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TomeEdge), "OnMouseUp")]
        public static bool TomeEdgeClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TomeNumber), "OnMouseUp")]
        public static bool TomeNumberClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TomeRun), "OnMouseUp")]
        public static bool TomeRunClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TownBuilding), "OnMouseUp")]
        public static bool TownBuildingClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TraitLevel), "OnMouseUp")]
        public static bool TraitLevelClickCapture()
        {
            if (DevTools.ShowUI && DevTools.lockAtOToggle.isOn)
                return false;
            return true;
        }

        /* devs patched __instance method in version 1.3.02
        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameManager), "Awake")]
        public static void GameManagerAwakePrefix(ref GameManager __instance)
        {
            Traverse.Create(__instance).Field("pDXEnabled").SetValue(!(medsConsistency.Value));
        }*/


        [HarmonyPrefix]
        [HarmonyPatch(typeof(MainMenuManager), "CreatePDXDropdowns")]
        public static bool CreatePDXDropdownsPrefix(ref MainMenuManager __instance)
        {
            if (medsConsistency.Value)
            {
                __instance.ResetPDXScreens();
                __instance.paradoxT.gameObject.SetActive(false);
                return false; // do not run original method
            }
            return true; // run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MainMenuManager), "ShowPDXPreLogin")]
        public static bool ShowPDXPreLoginPrefix(ref MainMenuManager __instance)
        {
            if (medsConsistency.Value)
            {
                __instance.ResetPDXScreens();
                __instance.paradoxT.gameObject.SetActive(false);
                return false; // do not run original method
            }
            return true; // run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MainMenuManager), "ShowPDXLogin")]
        public static bool ShowPDXLoginPrefix(ref MainMenuManager __instance)
        {
            if (medsConsistency.Value)
            {
                __instance.ResetPDXScreens();
                __instance.paradoxT.gameObject.SetActive(false);
                return false; // do not run original method
            }
            return true; // run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MainMenuManager), "ShowPDXLogged")]
        public static bool ShowPDXLoggedPrefix(ref MainMenuManager __instance)
        {
            if (medsConsistency.Value)
            {
                __instance.ResetPDXScreens();
                __instance.paradoxT.gameObject.SetActive(false);
                return false; // do not run original method
            }
            return true; // run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Paradox.Startup), "ShowDocumentFromStartup")]
        public static bool ShowDocumentFromStartupPrefix()
        {
            if (medsConsistency.Value)
            {
                Paradox.Startup.waitingForLoginDocuments = false;
                MainMenuManager.Instance.paradoxDocumentPopup.gameObject.SetActive(false);
                return false; // do not run original method
            }
            return true; // run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Paradox.Telemetry), "SendStartGame")]
        public static bool SendStartGamePrefix()
        {
            return !medsConsistency.Value; // do not run original method if Consistency is enabled
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Paradox.Telemetry), "SendPlaysessionStart")]
        public static bool SendPlaysessionStartPrefix()
        {
            return !medsConsistency.Value; // do not run original method if Consistency is enabled
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Paradox.Telemetry), "SendPlaysessionEnd")]
        public static bool SendPlaysessionEndPrefix()
        {
            return !medsConsistency.Value; // do not run original method if Consistency is enabled
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Paradox.Telemetry), "SendActStart")]
        public static bool SendActStartPrefix()
        {
            return !medsConsistency.Value; // do not run original method if Consistency is enabled
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Paradox.Telemetry), "SendUnlock")]
        public static bool SendUnlockPrefix()
        {
            return !medsConsistency.Value; // do not run original method if Consistency is enabled
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AtOManager), "SetCurrentNode")]
        public static void SetCurrentNodePrefix(ref string _nodeName)
        {
            if (_nodeName == "sen_0" && !DevTools.inputStartingNode.Text.IsNullOrWhiteSpace() && DevTools.inputStartingNode.Text.ToLower() != "starting node")
                _nodeName = DevTools.inputStartingNode.Text.ToLower();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LogosManager), "Awake")]
        public static void LogosManagerAwakePrefix(ref LogosManager __instance)
        {
            if (medsSkipLogos.Value)
                __instance.srList.Clear();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AtOManager), "GetTeamNPCReward")]
        public static bool GetTeamNPCRewardPrefix(ref TierRewardData __result, ref AtOManager __instance)
        {
            int num = 0;
            string[] teamNPCAtO = __instance.GetTeamNPC();
            for (int index = 0; index < teamNPCAtO.Length; ++index)
            {
                if (teamNPCAtO[index] != null && teamNPCAtO[index] != "")
                {
                    NPCData npcData = Globals.Instance.GetNPC(teamNPCAtO[index]);
                    if (npcData != null)
                    {
                        if (npcData != null && __instance.PlayerHasRequirement(Globals.Instance.GetRequirementData("_tier2")) && npcData.UpgradedMob != null)
                            npcData = npcData.UpgradedMob;
                        if (npcData != null && __instance.GetNgPlus() > 0 && npcData.NgPlusMob != null)
                            npcData = npcData.NgPlusMob;
                        if (npcData != null && MadnessManager.Instance.IsMadnessTraitActive("despair") && npcData.HellModeMob != null)
                            npcData = npcData.HellModeMob;
                        if (npcData != null && npcData.TierReward != null && npcData.TierReward.TierNum > num)
                            num = npcData.TierReward.TierNum;
                    }
                }
            }
            __result = Globals.Instance.GetTierRewardData(num);
            return false; // do not run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AtOManager), "GetGoldFromCombat")]
        public static bool GetGoldFromCombatPrefix(ref int __result, ref AtOManager __instance)
        {
            int goldFromCombat = 0;
            string[] teamNPCAtO = __instance.GetTeamNPC();
            if (teamNPCAtO != null)
            {
                for (int index = 0; index < teamNPCAtO.Length; ++index)
                {
                    if (teamNPCAtO[index] != null && teamNPCAtO[index] != "")
                    {
                        NPCData npcData = Globals.Instance.GetNPC(teamNPCAtO[index]);
                        if (npcData != null)
                        {
                            if (npcData != null && __instance.PlayerHasRequirement(Globals.Instance.GetRequirementData("_tier2")) && npcData.UpgradedMob != null)
                                npcData = npcData.UpgradedMob;
                            if (npcData != null && __instance.GetNgPlus() > 0 && npcData.NgPlusMob != null)
                                npcData = npcData.NgPlusMob;
                            if (npcData != null && MadnessManager.Instance.IsMadnessTraitActive("despair") && npcData.HellModeMob != null)
                                npcData = npcData.HellModeMob;
                            if (npcData != null && npcData.GoldReward > 0)
                                goldFromCombat += npcData.GoldReward;
                        }
                    }
                }
            }
            __result = goldFromCombat;
            return false; // do not run original method
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AtOManager), "GetExperienceFromCombat")]
        public static bool GetExperienceFromCombatPrefix(ref int __result, ref AtOManager __instance)
        {
            int experienceFromCombat = 0;
            string[] teamNPCAtO = __instance.GetTeamNPC();
            if (teamNPCAtO != null)
            {
                for (int index = 0; index < teamNPCAtO.Length; ++index)
                {
                    if (teamNPCAtO[index] != null && teamNPCAtO[index] != "")
                    {
                        NPCData npcData = Globals.Instance.GetNPC(teamNPCAtO[index]);
                        if (npcData != null)
                        {
                            if (npcData != null && __instance.PlayerHasRequirement(Globals.Instance.GetRequirementData("_tier2")) && npcData.UpgradedMob != null)
                                npcData = npcData.UpgradedMob;
                            if (npcData != null && __instance.GetNgPlus() > 0 && npcData.NgPlusMob != null)
                                npcData = npcData.NgPlusMob;
                            if (npcData != null && MadnessManager.Instance.IsMadnessTraitActive("despair") && npcData.HellModeMob != null)
                                npcData = npcData.HellModeMob;
                            if (npcData != null && npcData.ExperienceReward > 0)
                                experienceFromCombat += npcData.ExperienceReward;
                        }
                    }
                }
            }
            __result = experienceFromCombat;
            return false; // do not run original method
        }
        /*[HarmonyPrefix]
        [HarmonyPatch(typeof(SaveManager), "SaveGame")]
        public static void SaveGamePrefix()
        {

        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SaveManager), "SaveGameTurn")]
        public static void SaveGameTurnPrefix()
        {

        }*/

        // all of the below is just for testing

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AI), "DoAI")]
        public static void DoAIPrefix()
        {
            LogDebug("DoAI");
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MatchManager), "GenerateDecksNPCs")]
        public static void GenerateDecksNPCsPrefix()
        {
            LogDebug("GenerateDecksNPCs");
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NPC), "BeginRound")]
        public static void BeginRoundPrefix()
        {
            LogDebug("BeginRound");
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NPC), "CreateOverDeck")]
        public static void CreateOverDeckPrefix()
        {
            LogDebug("CreateOverDeck");
        }

        // [HarmonyPrefix]
        // [HarmonyPatch(typeof(MatchManager), "AddCardToNPCDeck")]
        // public static void AddCardToNPCDeckPrefix(ref int npcIndex, ref string idCard)
        // {
        //     LogDebug("AddCardToNPCDeck: " + npcIndex.ToString() + ", " + idCard);
        // }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "TravelToThisNode")]
        public static void TravelToThisNodePrefix(ref MapManager __instance, Node _node)
        {
            Log.LogDebug("TravelToThisNode PREFIX");
            if (_node == null)
            {
                Log.LogDebug("node is null! :(");
            }
            else if (_node.nodeData == null)
            {
                Log.LogDebug("nodedata is null!");
            }
            else
            {
                Log.LogDebug("nodeid: " + _node.nodeData.NodeId);
            }
        }


        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "BeginMapContinue")]
        public static void BeginMapContinuePrefix(ref MapManager __instance)
        {
            Log.LogDebug("BeginMapContinue PREFIX");
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "PlayerSelectedNode")]
        public static void PlayerSelectedNodePrefix(ref MapManager __instance, Node _node)
        {
            Log.LogDebug("PlayerSelectedNode PREFIX");
            if (_node == null)
            {
                Log.LogDebug("PSN node null");
            }
            else if (_node.nodeData == null)
            {
                Log.LogDebug("PSN nodedata null");
            }
            else
            {
                Log.LogDebug("PSN node ID: " + _node.nodeData.NodeId);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "NET_PlayerSelectedNode")]
        public static void NET_PlayerSelectedNodePrefix(ref MapManager __instance)
        {
            Log.LogDebug("NET_PlayerSelectedNode PREFIX");
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MapManager), "Awake")]
        public static void AwakePostfix(ref MapManager __instance)
        {
            Log.LogDebug("MAPMANAGER POSTFIX");
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "GetNodeFromId")]
        public static void GetNodeFromIdPrefix(ref MapManager __instance, string nodeId)
        {
            Log.LogDebug("GetNodeFromId PREFIX: " + nodeId);
            /*foreach (KeyValuePair<string, Node> kvp in __instance.GetMapNodeDict())
                Plugin.Log.LogDebug("KVP KEY: " + kvp.Key);*/
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MapManager), "GetNodeFromId")]
        public static void GetNodeFromIdPostfix(ref MapManager __instance, Node __result)
        {
            Log.LogDebug("GetNodeFromId POSTFIX: ");
            /*foreach (KeyValuePair<string, Node> kvp in __instance.GetMapNodeDict())
                Plugin.Log.LogDebug("KVP KEY: " + kvp.Key);*/
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "GetMapNodes")]
        public static void GetMapNodesPrefix(ref MapManager __instance)
        {
            Log.LogDebug("GetMapNodesPrefix, worldtransform children: " + __instance.worldTransform.childCount);

        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TraitRollOver), "OnMouseEnter")]
        public static void TraitRollOverOnMouseEnter()
        {
            Log.LogDebug("TrailRollOver OnMouseEnter Prefix");
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TraitRollOver), "OnMouseEnter")]
        public static void TraitRollOverOnMouseEnter(ref TraitRollOver __instance)
        {
            Log.LogDebug("TrailRollOver OnMouseEnter Prefix");
            //if (__instance.td)
        }


        /*
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapManager), "IncludeMapPrefab")]
        public static void IncludeMapPrefabPrefix(ref MapManager __instance, string nodeId)
        {
            Log.LogDebug("IncludeMapPrefabPrefix, worldtransform children: " + __instance.worldTransform.childCount);
            Log.LogDebug("nodeId is " + nodeId);
            NodeData medsND = Globals.Instance.GetNodeData(nodeId);
            Log.LogDebug(medsND.NodeId);
            Log.LogDebug(medsND.NodeZone.ZoneId);

            for (int index1 = 0; index1 < __instance.mapList.Count; ++index1)
            {
                //Log.LogDebug("index1: " + index1.ToString());
                if (__instance.mapList[index1].name.ToLower() == medsND.NodeZone.ZoneId.ToLower())
                {

                    //Log.LogDebug("FOUND IT");
                    bool flag2 = false;
                    for (int index2 = 0; index2 < __instance.worldTransform.childCount; ++index2)
                    {
                        if (__instance.worldTransform.GetChild(index2).gameObject.name == __instance.mapList[index1].name)
                        {
                            //Log.LogDebug("FLAG2");
                            flag2 = true;
                            break;
                        }
                    }
                    if (!flag2)
                    {
                        //Log.LogDebug("NOFLAG2");
                        //UnityEngine.Object.Instantiate<GameObject>(__instance.mapList[index1], new Vector3(0.0f, 0.0f, 0.0f), Quaternion.identity, __instance.worldTransform).name = __instance.mapList[index1].name;
                    }
                }
                else
                {
                    //Log.LogDebug("Did not find: " + __instance.mapList[index1].name.ToLower());
                }
            }
        }*/

        /*[HarmonyPrefix]
        [HarmonyPatch(typeof(CharacterItem), "SetParalyze")]
        public static void SetParalyzePrefix(ref CharacterItem __instance, bool state)
        {
            List<SpriteRenderer> medsAnimatedSprites = Traverse.Create(__instance).Field("animatedSprites").GetValue<List<SpriteRenderer>>();
            Animator medsAnim = Traverse.Create(__instance).Field("anim").GetValue<Animator>();
            Dictionary<string, Material> medsAnimatedSpritesDefaultMaterial = Traverse.Create(__instance).Field("animatedSpritesDefaultMaterial").GetValue<Dictionary<string, Material>>();
            SpriteRenderer medsCharImageSR = Traverse.Create(__instance).Field("charImageSR").GetValue<SpriteRenderer>();
            Transform medsShadowSprite = Traverse.Create(__instance).Field("shadowSprite").GetValue<Transform>();
            Plugin.Log.LogDebug("Paralyze1");
            if (state && __instance.IsItemParalyzed())
                return;
            Plugin.Log.LogDebug("Paralyze2");
            if (!state && !__instance.IsItemParalyzed())
            {
                Plugin.Log.LogDebug("Paralyze2a");
                if (medsAnim != null)
                    medsAnim.speed = 1f;
                Plugin.Log.LogDebug("Paralyze2b");
                if (__instance.IsItemStealth() || __instance.IsItemTaunt())
                    return;
            }
            Plugin.Log.LogDebug("Paralyze3");
            if (medsAnimatedSprites != null && medsAnimatedSprites.Count > 0)
            {
                Plugin.Log.LogDebug("Paralyze3a");
                if (state && medsAnimatedSprites[0].sharedMaterial == __instance.paralyzeMaterial || !state && medsAnimatedSprites[0].sharedMaterial == medsAnimatedSpritesDefaultMaterial[medsAnimatedSprites[0].name])
                    return;
                Plugin.Log.LogDebug("Paralyze3b");
                if (state)
                {
                    Plugin.Log.LogDebug("Paralyze3bi");
                    if ((double)medsAnim.speed > 0.0)
                    {
                        Plugin.Log.LogDebug("Paralyze3bi1");
                        medsAnim.SetTrigger("hit");
                        // surely the below isn't it
                        //__instance.StartCoroutine(__instance.StopAnim());
                    }
                }
                else
                {
                    Plugin.Log.LogDebug("Paralyze3bii");
                    medsAnim.speed = 1f;
                }
                Plugin.Log.LogDebug("Paralyze3c");
                for (int index = 0; index < medsAnimatedSprites.Count; ++index)
                {
                    Plugin.Log.LogDebug("Paralyze3c index" + index.ToString());
                    if (state)
                    {
                        if ((bool)medsAnimatedSprites[index].transform.GetComponent("StealthHide"))
                        {
                            if (medsAnimatedSprites[index].gameObject.activeSelf)
                                medsAnimatedSprites[index].transform.gameObject.SetActive(false);
                        }
                        else
                            medsAnimatedSprites[index].sharedMaterial = __instance.paralyzeMaterial;
                    }
                    else if ((bool)medsAnimatedSprites[index].transform.GetComponent("StealthHide"))
                    {
                        if (!medsAnimatedSprites[index].gameObject.activeSelf)
                            medsAnimatedSprites[index].transform.gameObject.SetActive(true);
                    }
                    else
                        medsAnimatedSprites[index].sharedMaterial = medsAnimatedSpritesDefaultMaterial[medsAnimatedSprites[index].name];
                }
            }
            else if (state)
            {
                Plugin.Log.LogDebug("Paralyze3d");
                medsCharImageSR.sharedMaterial = __instance.paralyzeMaterial;
            }
            else
            {
                Plugin.Log.LogDebug("Paralyze3e");
                Plugin.Log.LogDebug("Paralyze3ei SR.name: " + medsCharImageSR.name);
                medsCharImageSR.sharedMaterial = medsAnimatedSpritesDefaultMaterial[medsCharImageSR.name];
                Plugin.Log.LogDebug("Paralyze3eii");
            }
            Plugin.Log.LogDebug("Paralyze4");
            if (state || !(medsShadowSprite != null) || medsShadowSprite.gameObject.activeSelf)
                return;
            Plugin.Log.LogDebug("Paralyze5");
            medsShadowSprite.gameObject.SetActive(true);
        }
        */
        /*
        // JANK TIME! WEE WOO
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MenuSaveButton), "SetGameData")]
        public static void SetGameDataPrefix(GameData _gameData, ref MenuSaveButton __instance)
        {
            NodeData nD = Globals.Instance.GetNodeData(_gameData.CurrentMapNode);
            if (_gameData.GameType == Enums.GameType.Adventure && nD != null && nD.NodeZone != null)
            {
                Plugin.Log.LogDebug("SetGameData zoneID: " + nD.NodeZone.ZoneId.ToLower());
                if (Globals.Instance.ZoneDataSource.ContainsKey(nD.NodeZone.ZoneId.ToLower()))
                {
                    Plugin.Log.LogDebug("CONTAINS ZONEID!");
                    string s = Globals.Instance.ZoneDataSource[nD.NodeZone.ZoneId.ToLower()].ZoneName;
                    Plugin.Log.LogDebug("getting text: " + s);
                    Plugin.Log.LogDebug("result: " + Texts.Instance.GetText(s));
                }
                else
                {
                    Plugin.Log.LogDebug("DOESNOTCONTAIN ZONEID!");
                    string s = nD.NodeZone.ZoneId.ToLower();
                    Plugin.Log.LogDebug("getting text: " + s);
                    Plugin.Log.LogDebug("result: " + Texts.Instance.GetText(s));
                }
            }
        }*/

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SteamManager), "SetObeliskScore")]
        public static bool SetObeliskScorePrefix(ref SteamManager __instance, int score, bool singleplayer = true)
        {
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SteamManager), "SetScore")]
        public static bool SetScorePrefix(ref SteamManager __instance, int score, bool singleplayer = true)
        {
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SteamManager), "SetSingularityScore")]
        public static bool SetSingularityScorePrefix(ref SteamManager __instance, int score, bool singleplayer = true)
        {
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SteamManager), "SetObeliskScoreLeaderboard")]
        public static bool SetObeliskScoreLeaderboardPrefix(ref SteamManager __instance, int score, bool singleplayer = true)
        {
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SteamManager), "SetScoreLeaderboard")]
        public static bool SetScoreLeaderboardPrefix(ref SteamManager __instance, int score, bool singleplayer = true)
        {
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SteamManager), "SetSingularityScoreLeaderboard")]
        public static bool SetSingularityScoreLeaderboardPrefix(ref SteamManager __instance, int score, bool singleplayer = true)
        {
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Functions), nameof(Functions.GetRandomCardIdByTypeAndRandomRarity))]

        public static bool GetRandomCardIdByTypeAndRandomRarityPrefix(ref string __result, Enums.CardType _cardType)
        {
            // LogDebug("GetRandomCardIdByTypeAndRandomRarityPrefix");
            int randInt = MatchManager.Instance.Random.GetRandomIntRange(0, Globals.Instance.CardListByType[_cardType].Count);
            if (Globals.Instance.CardListByType[_cardType].Count == 0)
            {
                // LogDebug("No cards found");
                return false;
            }
            string cardId = Globals.Instance.CardListByType[_cardType][randInt];
            CardRealtimeData cardData;
            if (_cardType == Enums.CardType.Food)
            {
                LogDebug($"GetRandomCardIdByTypeAndRandomRarityPrefix - Attempting to generate Food: {cardId}");

                randInt = MatchManager.Instance.Random.GetRandomIntRange(0, 100);
                if (randInt > 75)
                {
                    cardData = Globals.Instance.GetCardData(cardId, false);
                    if (cardData.UpgradesToRare != null)
                    {
                        __result = cardData.UpgradesToRare.Id;
                    }
                    else
                    {
                        __result = cardId;
                    }
                }
                else
                {
                    __result = cardId;
                }
                return false;
            }
            cardData = Globals.Instance.GetCardData(cardId, false);
            // CardRealtimeData cardData = Globals.Instance.GetCardData(Globals.Instance.CardListByType[_cardType][MatchManager.Instance.GetRandomIntRange(0, Globals.Instance.CardListByType[_cardType].Count)], false);
            if (cardData == null)
            {
                LogDebug($"GetRandomCardIdByTypeAndRandomRarityPrefix - CardRealtimeData is null for cardId: {cardId}");
                // __result = "";
                return false;
            }
            __result = Functions.GetCardByRarity(MatchManager.Instance.Random.GetRandomIntRange(0, 100), cardData);
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MapManager), "Start")]
        public static void StartPostfix(ref MapManager __instance)
        {
            if (!medsExportNode || !medsExportNodePositions.Value)
            {
                return;
            }
            LogDebug("MapManagerStartPostfix");
            Node[] foundNodes = Resources.FindObjectsOfTypeAll<Node>();
            LogDebug("Found " + foundNodes.Length + " nodes on Map Start");
            foreach (Node n in foundNodes)
            {
                medsNodeSource[n.name] = n;
            }
            LogDebug("Starting export of nodes and roads");
            ExtractData(Patches.medsNodeDataSourceGlobal.Select(item => item.Value).ToArray());
            medsExportNode = false;
            MapNodeExport();
            RoadExport(false);
        }

        // Removed [HarmonyPatch(typeof(Globals), "GetResourceEffect")]:
        // the 2.0.x game build dropped Globals.GetResourceEffect, the vfxAux dictionary and the
        // "Effects/<id>" Resources scheme entirely. HarmonyX aborts PatchAll when a patch target
        // cannot be resolved, which silently disabled every patch class declared after this one,
        // so this obsolete prefix is left out on purpose.
    }
}
