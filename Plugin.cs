using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using System.Collections.Generic;
using System.Reflection.Emit;
using _Modules.UITitle.CreateRoom;
using TMPro;
using Doozy.Runtime.UIManager.Components;

namespace MaxPlayersLimit
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    [BepInDependency("rer.wmo.mods.corelibrary", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance { get; private set; }
        public static ManualLogSource Log { get; private set; }
        
        public const int MaxPossiblePlayers = 12;
        
        public static int SelectedMaxPlayers { get; set; } = 4;
        
        public const bool PatchClientMatchmaking = true;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            var harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            harmony.PatchAll(typeof(PhotonMultiplayerManagerPatch));
            harmony.PatchAll(typeof(CreateRoomPanelPatch));
            harmony.PatchAll(typeof(UITitleMenuManagerPatch));
            harmony.PatchAll(typeof(UIGameManagerPatch));
            harmony.PatchAll(typeof(PhotonControllerPatch));
            PhotonMultiplayerManagerPatch.PatchStartGameMoveNext(harmony);
        }
    }

    // Patch the MAX_PLAYERS constant in PhotonMultiplayerManager
    [HarmonyPatch(typeof(PhotonMultiplayerManager))]
    public class PhotonMultiplayerManagerPatch
    {
        public static int GetSelectedMaxPlayers()
        {
            Plugin.Log.LogInfo($"[GetSelectedMaxPlayers] Returning: {Plugin.SelectedMaxPlayers}");
            return Plugin.SelectedMaxPlayers;
        }

        /// <summary>
        /// Used for join-side checks (JoinSession client pre-check, OnPlayerJoined).
        /// On the host/server: enforces SelectedMaxPlayers (the room creator's choice).
        /// On clients: returns MaxPossiblePlayers so they never self-reject.
        /// The host is the authoritative enforcer of the player limit.
        /// </summary>
        public static int GetMaxPlayersForJoinCheck()
        {
            try
            {
                var instance = PhotonMultiplayerManager.Instance;
                if (instance != null)
                {
                    // Access _runner.IsServer via reflection to avoid Fusion.Runtime dependency
                    var runnerField = AccessTools.Field(typeof(PhotonMultiplayerManager), "_runner");
                    var runner = runnerField?.GetValue(instance);
                    if (runner != null)
                    {
                        var isServerProp = runner.GetType().GetProperty("IsServer");
                        if (isServerProp != null && (bool)isServerProp.GetValue(runner))
                        {
                            Plugin.Log.LogInfo($"[GetMaxPlayersForJoinCheck] Server enforcing: {Plugin.SelectedMaxPlayers}");
                            return Plugin.SelectedMaxPlayers;
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[GetMaxPlayersForJoinCheck] Error checking IsServer: {ex.Message}");
            }
            Plugin.Log.LogInfo($"[GetMaxPlayersForJoinCheck] Client deferring to server, allowing up to: {Plugin.MaxPossiblePlayers}");
            return Plugin.MaxPossiblePlayers;
        }

        public static void PatchStartGameMoveNext(Harmony harmony)
        {
            try
            {
                // Find the compiler-generated state machine for StartGame dynamically
                // The suffix (d__N) changes between game versions, so we search by prefix
                System.Type stateMachine = null;
                foreach (var nested in typeof(PhotonMultiplayerManager).GetNestedTypes(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
                {
                    if (nested.Name.StartsWith("<StartGame>d__"))
                    {
                        stateMachine = nested;
                        Plugin.Log.LogInfo($"Found StartGame state machine: {nested.Name}");
                        break;
                    }
                }
                if (stateMachine == null)
                {
                    Plugin.Log.LogError("Could not find <StartGame> state machine type in PhotonMultiplayerManager");
                    return;
                }

                var moveNext = AccessTools.Method(stateMachine, "MoveNext");
                if (moveNext == null)
                {
                    Plugin.Log.LogError("Could not find MoveNext method in state machine");
                    return;
                }

                harmony.Patch(moveNext,
                    transpiler: new HarmonyMethod(typeof(PhotonMultiplayerManagerPatch), nameof(StartGameMoveNextTranspiler)));
                
                Plugin.Log.LogInfo("Successfully patched StartGame state machine's MoveNext with transpiler");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Failed to patch StartGame state machine: {ex}");
            }
        }

        static IEnumerable<CodeInstruction> StartGameMoveNextTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            var maxPlayersField = AccessTools.Field(typeof(PhotonMultiplayerManager), "MAX_PLAYERS");
            var getSelectedMethod = AccessTools.Method(typeof(PhotonMultiplayerManagerPatch), nameof(GetSelectedMaxPlayers));
            
            int patchCount = 0;
            for (int i = 0; i < codes.Count; i++)
            {
                // Find ldsfld MAX_PLAYERS and replace with call to our method
                if (codes[i].LoadsField(maxPlayersField))
                {
                    Plugin.Log.LogInfo($"[Transpiler] Found MAX_PLAYERS read at IL_{i:X4}, replacing with GetSelectedMaxPlayers() call");
                    codes[i] = new CodeInstruction(OpCodes.Call, getSelectedMethod);
                    patchCount++;
                }
            }
            
            Plugin.Log.LogInfo($"[Transpiler] Replaced {patchCount} MAX_PLAYERS reads in StartGame state machine");
            return codes;
        }

        [HarmonyPatch("JoinSession")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> JoinSessionTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            var maxPlayersField = AccessTools.Field(typeof(PhotonMultiplayerManager), "MAX_PLAYERS");
            
            int fieldPatchCount = 0;
            int literalPatchCount = 0;
            
            // JoinSession runs on the JOINING client before connecting.
            // The client doesn't know the host's SelectedMaxPlayers yet,
            // so we use MaxPossiblePlayers for all checks here.
            // The host enforces the real limit via OnPlayerJoined server-side.
            for (int i = 0; i < codes.Count; i++)
            {
                // Replace ldsfld MAX_PLAYERS (Client-mode: num2 < MAX_PLAYERS)
                if (codes[i].LoadsField(maxPlayersField))
                {
                    codes[i] = new CodeInstruction(OpCodes.Ldc_I4, Plugin.MaxPossiblePlayers);
                    fieldPatchCount++;
                }
                // Replace hardcoded literal 4 (Auto-mode: num < 4)
                else if (codes[i].opcode == OpCodes.Ldc_I4_4)
                {
                    codes[i] = new CodeInstruction(OpCodes.Ldc_I4, Plugin.MaxPossiblePlayers);
                    literalPatchCount++;
                }
            }
            
            Plugin.Log.LogInfo($"[JoinSession Transpiler] Replaced {fieldPatchCount} MAX_PLAYERS field reads and {literalPatchCount} literal 4s with MaxPossiblePlayers ({Plugin.MaxPossiblePlayers})");
            return codes;
        }
    }

    [HarmonyPatch(typeof(UIGameManager))]
    public class UIGameManagerPatch
    {
        [HarmonyPatch("RefreshPlayerCountText")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> RefreshPlayerCountTextTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            var maxPlayersField = AccessTools.Field(typeof(PhotonMultiplayerManager), "MAX_PLAYERS");
            var getSelectedMethod = AccessTools.Method(typeof(PhotonMultiplayerManagerPatch), nameof(PhotonMultiplayerManagerPatch.GetSelectedMaxPlayers));
            
            for (int i = 0; i < codes.Count; i++)
            {
                // Find ldsfld MAX_PLAYERS and replace with call to our method
                if (codes[i].LoadsField(maxPlayersField))
                {
                        codes[i] = new CodeInstruction(OpCodes.Call, getSelectedMethod);
                }
            }
            
            return codes;
        }
    }

    // Patch OnPlayerJoined to replace the hardcoded >= 5 player count check
    // This runs on all peers (host + clients) after a successful Photon connection
    [HarmonyPatch(typeof(PhotonController))]
    public class PhotonControllerPatch
    {
        [HarmonyPatch("OnPlayerJoined")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> OnPlayerJoinedTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            // Use GetMaxPlayersForJoinCheck: on host returns SelectedMaxPlayers (enforces limit),
            // on clients returns MaxPossiblePlayers (defers to host)
            var getJoinCheckMethod = AccessTools.Method(typeof(PhotonMultiplayerManagerPatch), nameof(PhotonMultiplayerManagerPatch.GetMaxPlayersForJoinCheck));
            
            int patchCount = 0;
            for (int i = 0; i < codes.Count; i++)
            {
                // The vanilla code does: if (runner.SessionInfo.PlayerCount >= 5)
                // Replace the literal 5 with (GetMaxPlayersForJoinCheck() + 1)
                if (codes[i].opcode == OpCodes.Ldc_I4_5)
                {
                    codes[i] = new CodeInstruction(OpCodes.Call, getJoinCheckMethod);
                    codes.Insert(i + 1, new CodeInstruction(OpCodes.Ldc_I4_1));
                    codes.Insert(i + 2, new CodeInstruction(OpCodes.Add));
                    patchCount++;
                    i += 2;
                }
            }
            
            Plugin.Log.LogInfo($"[OnPlayerJoined Transpiler] Replaced {patchCount} hardcoded player count checks with GetMaxPlayersForJoinCheck()+1");
            return codes;
        }
    }

    [HarmonyPatch]
    public class UITitleMenuManagerPatch
    {
        private static bool uiCreated = false;

        [HarmonyPatch(typeof(UITitleMenuManager), "Start")]
        [HarmonyPostfix]
        static void StartPostfix(UITitleMenuManager __instance)
        {
            if (!uiCreated)
            {
                uiCreated = true;
            }
        }
    }
    
    [HarmonyPatch]
    public class CreateRoomPanelPatch
    {
        [HarmonyPatch(typeof(CreateRoomPanelUI), "Start")]
        [HarmonyPostfix]
        static void StartPostfix(CreateRoomPanelUI __instance)
        {
            TryInjectPanel(__instance);
        }

        [HarmonyPatch(typeof(CreateRoomPanelUI), "Show")]
        [HarmonyPrefix]
        static void ShowPrefix(CreateRoomPanelUI __instance)
        {
            TryInjectPanel(__instance);
        }

        [HarmonyPatch(typeof(CreateRoomPanelUI), "InitOnValuePanelChanged")]
        [HarmonyPrefix]
        static void InitPrefix(CreateRoomPanelUI __instance)
        {
            TryInjectPanel(__instance);
        }

        private static void TryInjectPanel(CreateRoomPanelUI __instance)
        {
            try
            {
                var listPanelField = AccessTools.Field(typeof(CreateRoomPanelUI), "_listPanel");
                if (listPanelField == null)
                {
                    Plugin.Log.LogError("Could not find _listPanel field!");
                    return;
                }
                
                var listPanel = listPanelField.GetValue(__instance) as System.Collections.IList;
                if (listPanel == null)
                {
                    Plugin.Log.LogError("_listPanel is null!");
                    return;
                }

                bool alreadyExists = false;
                foreach (var panel in listPanel)
                {
                    if (panel != null && panel is MaxPlayersSettingPanel)
                    {
                        alreadyExists = true;
                        break;
                    }
                }

                if (alreadyExists)
                {
                    Plugin.Log.LogInfo("MaxPlayers panel already exists, skipping injection.");
                    return;
                }
                                
                Plugin.Log.LogInfo($"Found _listPanel with {listPanel.Count} existing panels");
                
                if (listPanel.Count > 0)
                {
                    // Get the first panel to use as a template
                    var templatePanel = listPanel[0] as CreateGameSettingPanelBase;
                    if (templatePanel != null)
                    {
                        CreateMaxPlayersPanel(templatePanel.transform.parent, listPanel, __instance);
                    }
                    else
                    {
                        Plugin.Log.LogError("First panel in list is not a CreateGameSettingPanelBase!");
                    }
                }
                else
                {
                    Plugin.Log.LogError("_listPanel is empty!");
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Failed to inject MaxPlayers: {ex}");
            }
        }

        private static void CreateMaxPlayersPanel(Transform parent, System.Collections.IList listPanel, CreateRoomPanelUI createRoomPanel)
        {
            var templatePanel = listPanel[0] as CreateGameSettingPanelBase;
                        
            GameObject clonedPanel = UnityEngine.Object.Instantiate(templatePanel.gameObject, parent);
            clonedPanel.name = "MaxPlayersPanel";
            
            Plugin.Log.LogInfo($"Cloned panel created: {clonedPanel.name}");
            
            var originalCompType = templatePanel.GetType();
            var originalComp = clonedPanel.GetComponent(originalCompType);
            if (originalComp != null)
            {
                UnityEngine.Object.DestroyImmediate(originalComp);
                Plugin.Log.LogInfo($"Removed original component: {originalCompType.Name}");
            }
            
            // Add our custom panel component
            var maxPlayersPanel = clonedPanel.AddComponent<MaxPlayersSettingPanel>();
            SetupPanelReferences(clonedPanel, maxPlayersPanel);
            
            // Insert at index 2 
            int insertIndex = System.Math.Min(2, listPanel.Count);
            listPanel.Insert(insertIndex, maxPlayersPanel);
            
            var templateRect = templatePanel.GetComponent<UnityEngine.RectTransform>();
            var clonedRect = clonedPanel.GetComponent<UnityEngine.RectTransform>();
            
            if (templateRect != null && clonedRect != null)
            {
                // Calculate the spacing between panels - use the original spacing from the game
                float spacing = 60f; // Reduced spacing for more compact layout
                
                // Try to get spacing from existing panels
                if (listPanel.Count >= 2)
                {
                    var panel0 = (listPanel[0] as CreateGameSettingPanelBase).GetComponent<UnityEngine.RectTransform>();
                    var panel1 = (listPanel[1] as CreateGameSettingPanelBase).GetComponent<UnityEngine.RectTransform>();
                    if (panel0 != null && panel1 != null)
                    {
                        float calculatedSpacing = System.Math.Abs(panel0.anchoredPosition.y - panel1.anchoredPosition.y);
                        // Use the original game spacing
                        spacing = calculatedSpacing;
                        Plugin.Log.LogInfo($"Using original game spacing: {spacing}");
                    }
                }
                
                var difficultyPanel = (listPanel[1] as CreateGameSettingPanelBase).GetComponent<UnityEngine.RectTransform>();
                if (difficultyPanel != null)
                {
                    float newY = difficultyPanel.anchoredPosition.y - spacing;
                    clonedRect.anchoredPosition = new UnityEngine.Vector2(difficultyPanel.anchoredPosition.x, newY);
                    
                    // Move all panels after this one down
                    for (int i = insertIndex + 1; i < listPanel.Count; i++)
                    {
                        var panelToMove = (listPanel[i] as CreateGameSettingPanelBase).GetComponent<UnityEngine.RectTransform>();
                        if (panelToMove != null)
                        {
                            float oldY = panelToMove.anchoredPosition.y;
                            panelToMove.anchoredPosition = new UnityEngine.Vector2(panelToMove.anchoredPosition.x, oldY - spacing);
                        }
                    }
                }
            }
            
            clonedPanel.transform.SetSiblingIndex(insertIndex);
            clonedPanel.SetActive(true);
            
            // Move the START GAME button down by accessing it from the CreateRoomPanelUI instance
            var startButtonField = AccessTools.Field(typeof(CreateRoomPanelUI), "_startButton");
            if (startButtonField != null)
            {
                var startButton = startButtonField.GetValue(createRoomPanel) as UIButton;
                if (startButton != null)
                {
                    var buttonRect = startButton.GetComponent<UnityEngine.RectTransform>();
                    if (buttonRect != null && templateRect != null)
                    {
                        float oldButtonY = buttonRect.anchoredPosition.y;
                        // Move it down by the spacing amount we calculated, plus extra margin
                        float spacing = 60f;
                        if (listPanel.Count >= 2)
                        {
                            var panel0 = (listPanel[0] as CreateGameSettingPanelBase).GetComponent<UnityEngine.RectTransform>();
                            var panel1 = (listPanel[1] as CreateGameSettingPanelBase).GetComponent<UnityEngine.RectTransform>();
                            if (panel0 != null && panel1 != null)
                            {
                                spacing = System.Math.Abs(panel0.anchoredPosition.y - panel1.anchoredPosition.y);
                            }
                        }
                        // Add extra margin to ensure the button is below the panel completely
                        float buttonOffset = spacing + 40f;
                        buttonRect.anchoredPosition = new UnityEngine.Vector2(buttonRect.anchoredPosition.x, oldButtonY - buttonOffset);
                        Plugin.Log.LogInfo($"Moved START GAME button from Y:{oldButtonY} to Y:{oldButtonY - buttonOffset}");
                    }
                }
                else
                {
                    Plugin.Log.LogWarning("Could not find _startButton!");
                }
            }
            
            Plugin.Log.LogInfo($"Max Players panel inserted at index {insertIndex}. List now has {listPanel.Count} panels.");
        }
        
        private static void SetupPanelReferences(GameObject panelObj, MaxPlayersSettingPanel panel)
        {
            var allTexts = panelObj.GetComponentsInChildren<TextMeshProUGUI>(true);
            TextMeshProUGUI labelText = null;
            TextMeshProUGUI valueText = null;
            
            Plugin.Log.LogInfo($"Found {allTexts.Length} TextMeshProUGUI components");
            
            foreach (var text in allTexts)
            {
                Plugin.Log.LogInfo($"Text component: {text.gameObject.name} = '{text.text}'");
                
                if (text.text.Contains("SCENARIO") || text.text.Contains("Scenario"))
                {
                    labelText = text;
                    labelText.text = "MAX PLAYERS";
                    Plugin.Log.LogInfo($"Changed label text to MAX PLAYERS");
                }
                else if (text.gameObject.name.Contains("Value") || text.gameObject.name.Contains("Text") || 
                         text.text == "The Outbreak" || text.text.Length < 4)
                {
                    if (valueText == null)
                    {
                        valueText = text;
                        Plugin.Log.LogInfo($"Set value text from: '{text.text}'");
                    }
                }
            }
            
            var buttons = panelObj.GetComponentsInChildren<UIButton>(true);
            UIButton leftButton = null;
            UIButton rightButton = null;
            
            foreach (var btn in buttons)
            {
                if (btn.gameObject.name.Contains("Left"))
                {
                    leftButton = btn;
                }
                else if (btn.gameObject.name.Contains("Right"))
                {
                    rightButton = btn;
                }
            }
            
            panel.Initialize(valueText, leftButton, rightButton);
            
        }
    }
}
