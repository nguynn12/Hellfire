using Hellfire.Networking;
using Hellfire.Player;
using TMPro;
using UnityEngine;

namespace Hellfire.UI
{
    internal sealed class ExpeditionContextHUD : MonoBehaviour
    {
        private TMP_Text _instructions;
        private float _next;

        private void Start()
        {
            _instructions = InfernalTheme.Label(transform, "MapInstructions", "", 0, -298, 650, 68, 21);
        }

        private void LateUpdate()
        {
            if (!_instructions || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .2f;
            if (GameplayHUD.BlocksGameplayInput || !GameManager.Instance || !GameManager.Instance.CanPlayerMove() ||
                !PlayerMovement.LocalInstance || !PlayerMovement.LocalInstance.TryGetComponent<PlayerStats>(out var player))
            {
                _instructions.text = "";
                return;
            }

            string prompt = player.NearbyFacility() switch
            {
                1 => "E  STATS ALTAR",
                2 => "E  WEAPON WORKBENCH",
                3 => "E  SUPPLY STATION",
                _ => ""
            };
            if (GameManager.Instance.SelectedMap.Value == ExpeditionMap.Citadel)
                prompt += $"\nTAB  PLAYER STATUS   ·   RED {player.RedCrystals.Value}   ·   GREEN {player.GreenCrystals.Value}";
            _instructions.text = prompt;
        }
    }
}
