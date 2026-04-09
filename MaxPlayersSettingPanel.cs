using System;
using System.Collections.Generic;
using UnityEngine;
using _Modules.UITitle.CreateRoom;
using TMPro;
using Doozy.Runtime.UIManager.Components;

namespace MaxPlayersLimit
{
    public class MaxPlayersSettingPanel : CreateGameSettingPanelBase
    {
        private int currentIndex;
        private readonly int[] playerOptions = { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };

        private TextMeshProUGUI valueText;
        private UIButton leftButton;
        private UIButton rightButton;

        public void Initialize(TextMeshProUGUI valueTextComp, UIButton leftBtn, UIButton rightBtn)
        {
            valueText = valueTextComp;
            leftButton = leftBtn;
            rightButton = rightBtn;
            
            currentIndex = System.Array.IndexOf(playerOptions, Plugin.SelectedMaxPlayers);
            if (currentIndex < 0)
            {
                currentIndex = 2;
                Plugin.SelectedMaxPlayers = 4;
            }
            
            // Remove old listeners
            leftButton.onClickEvent.RemoveAllListeners();
            rightButton.onClickEvent.RemoveAllListeners();
            
            // Add our listeners
            leftButton.onClickEvent.AddListener(OnLeftClick);
            rightButton.onClickEvent.AddListener(OnRightClick);
            
            // Set initial value
            UpdateDisplay();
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
            if (valueText != null)
            {
                valueText.text = playerOptions[currentIndex].ToString();
            }
            
            Plugin.SelectedMaxPlayers = playerOptions[currentIndex];

            if (leftButton != null)
                leftButton.interactable = currentIndex > 0;
            if (rightButton != null)
                rightButton.interactable = currentIndex < playerOptions.Length - 1;
            
            OnValueChangedAction(currentIndex);
        }

        public override void OnValueChangedAction(int index)
        {
            IsCurrentValueValid = true;
            OnChangeValueEvent?.Invoke(true);
        }

        public override void SetDataWhenCreateGame(bool isLoad)
        {
            Plugin.SelectedMaxPlayers = playerOptions[currentIndex];
            Plugin.Log.LogInfo($"Creating game with max players: {Plugin.SelectedMaxPlayers}");
        }
    }
}
