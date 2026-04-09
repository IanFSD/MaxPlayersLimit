using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;

namespace MaxPlayersLimit
{
    public class MaxPlayersVisualUI : MonoBehaviour
    {
        private GameObject panelObject;
        private TextMeshProUGUI valueText;
        private Button leftButton;
        private Button rightButton;
        
        private int currentIndex = 4; // Default to 8 players (index 4 = 8 players)
        private readonly int[] playerOptions = { 4, 5, 6, 7, 8 };

        public void CreateUI(Transform parent)
        {
            // main panel container
            panelObject = new GameObject("MaxPlayersSettingPanel");
            panelObject.transform.SetParent(parent, false);
            
            RectTransform panelRect = panelObject.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0, 0);
            panelRect.anchorMax = new Vector2(1, 1);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = Vector2.zero;
            
            // Background
            Image panelBg = panelObject.AddComponent<Image>();
            panelBg.color = new Color(0.05f, 0.05f, 0.05f, 0.7f);
            
            // Label text
            GameObject labelObj = new GameObject("Label");
            labelObj.transform.SetParent(panelObject.transform, false);
            TextMeshProUGUI labelText = labelObj.AddComponent<TextMeshProUGUI>();
            labelText.text = "MAX PLAYERS";
            labelText.fontSize = 24;
            labelText.alignment = TextAlignmentOptions.MidlineLeft;
            labelText.color = new Color(0.8f, 0.8f, 0.8f);
            labelText.fontStyle = FontStyles.Bold;
            
            RectTransform labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0.05f, 0);
            labelRect.anchorMax = new Vector2(0.4f, 1);
            labelRect.offsetMin = new Vector2(20, 0);
            labelRect.offsetMax = new Vector2(-10, 0);
            
            // Left arrow button
            leftButton = CreateArrowButton("LeftButton", panelObject.transform, 
                new Vector2(0.55f, 0.25f), new Vector2(0.62f, 0.75f), "<", OnLeftClick);
            
            // Value display
            GameObject valueObj = new GameObject("Value");
            valueObj.transform.SetParent(panelObject.transform, false);
            valueText = valueObj.AddComponent<TextMeshProUGUI>();
            valueText.text = "8";
            valueText.fontSize = 36;
            valueText.fontStyle = FontStyles.Bold;
            valueText.alignment = TextAlignmentOptions.Center;
            valueText.color = new Color(1f, 1f, 1f);
            
            RectTransform valueRect = valueObj.GetComponent<RectTransform>();
            valueRect.anchorMin = new Vector2(0.62f, 0.2f);
            valueRect.anchorMax = new Vector2(0.73f, 0.8f);
            valueRect.offsetMin = Vector2.zero;
            valueRect.offsetMax = Vector2.zero;
            
            // Right arrow button
            rightButton = CreateArrowButton("RightButton", panelObject.transform,
                new Vector2(0.73f, 0.25f), new Vector2(0.8f, 0.75f), ">", OnRightClick);
            
            // Info text
            GameObject infoObj = new GameObject("Info");
            infoObj.transform.SetParent(panelObject.transform, false);
            TextMeshProUGUI infoText = infoObj.AddComponent<TextMeshProUGUI>();
            infoText.text = "PLAYERS";
            infoText.fontSize = 20;
            infoText.alignment = TextAlignmentOptions.MidlineLeft;
            infoText.color = new Color(0.6f, 0.6f, 0.6f);
            
            RectTransform infoRect = infoObj.GetComponent<RectTransform>();
            infoRect.anchorMin = new Vector2(0.8f, 0);
            infoRect.anchorMax = new Vector2(0.95f, 1);
            infoRect.offsetMin = new Vector2(10, 0);
            infoRect.offsetMax = new Vector2(-10, 0);
            
            UpdateDisplay();
        }

        private Button CreateArrowButton(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, 
            string text, UnityEngine.Events.UnityAction onClick)
        {
            GameObject buttonObj = new GameObject(name);
            buttonObj.transform.SetParent(parent, false);
            
            RectTransform rect = buttonObj.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            
            Image image = buttonObj.AddComponent<Image>();
            image.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            
            Button button = buttonObj.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            
            var colors = button.colors;
            colors.normalColor = new Color(0.15f, 0.15f, 0.15f, 1f);
            colors.highlightedColor = new Color(0.25f, 0.35f, 0.6f, 1f);
            colors.pressedColor = new Color(0.2f, 0.5f, 0.9f, 1f);
            colors.disabledColor = new Color(0.1f, 0.1f, 0.1f, 0.5f);
            button.colors = colors;
            
            // Button text
            GameObject textObj = new GameObject("Text");
            textObj.transform.SetParent(buttonObj.transform, false);
            TextMeshProUGUI buttonText = textObj.AddComponent<TextMeshProUGUI>();
            buttonText.text = text;
            buttonText.fontSize = 32;
            buttonText.fontStyle = FontStyles.Bold;
            buttonText.alignment = TextAlignmentOptions.Center;
            buttonText.color = Color.white;
            
            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            
            return button;
        }

        private void OnLeftClick()
        {
            if (currentIndex > 0)
            {
                currentIndex--;
                UpdateDisplay();
            }
        }

        private void OnRightClick()
        {
            if (currentIndex < playerOptions.Length - 1)
            {
                currentIndex++;
                UpdateDisplay();
            }
        }

        private void UpdateDisplay()
        {
            int selectedPlayers = playerOptions[currentIndex];
            valueText.text = selectedPlayers.ToString();
            Plugin.SelectedMaxPlayers = selectedPlayers;
            
            leftButton.interactable = currentIndex > 0;
            rightButton.interactable = currentIndex < playerOptions.Length - 1;
            
            Plugin.Log.LogInfo($"Max players selected: {selectedPlayers}");
        }

        public void Show()
        {
            if (panelObject != null)
                panelObject.SetActive(true);
        }

        public void Hide()
        {
            if (panelObject != null)
                panelObject.SetActive(false);
        }
    }
}
