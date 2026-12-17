using Hellfire.Networking;
using Hellfire.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hellfire.UI
{
    internal sealed class ExpeditionLobbyPanel : MonoBehaviour
    {
        private Button _map;
        private Button _campaign;
        private Button _operator;
        private TMP_Text _mapLabel;
        private TMP_Text _campaignLabel;
        private TMP_Text _operatorLabel;
        private bool _creditsShown;

        private void Start()
        {
            var canvas = GetComponentInParent<Canvas>().rootCanvas.transform;
            _map = InfernalTheme.ActionButton(canvas, "SelectMap", "MAP", 0, 329, 460, 52);
            _campaign = InfernalTheme.ActionButton(canvas, "CampaignMode", "MODE", -455, 329, 320, 52);
            _operator = InfernalTheme.ActionButton(canvas, "ExpeditionOperator", "OPERATOR", 455, 329, 350, 52);
            _mapLabel = _map.GetComponentInChildren<TMP_Text>();
            _campaignLabel = _campaign.GetComponentInChildren<TMP_Text>();
            _operatorLabel = _operator.GetComponentInChildren<TMP_Text>();
            _map.onClick.AddListener(() => GameManager.Instance?.SelectNextMap());
            _campaign.onClick.AddListener(() => GameManager.Instance?.ToggleCampaign());
            _operator.onClick.AddListener(() =>
            {
                if (PlayerIdentity.LocalIdentity is { } player)
                    OperatorDesk.Open(GetComponent<LobbyUI>(), player.SelectedOperator.Value);
            });
        }

        private void LateUpdate()
        {
            var game = GameManager.Instance;
            if (!_map || !game || !game.IsSpawned) return;

            _mapLabel.text = GameManager.DisplayMap(game.SelectedMap.Value);
            _campaignLabel.text = game.Campaign.Value ? "CAMPAIGN" : "INDEPENDENT MAP";
            bool setup = game.CurrentState.Value == GameState.Lobby && !game.IntroPlaying.Value && !game.CampaignLocked.Value;
            _map.interactable = game.IsServer && setup && !game.Campaign.Value;
            _campaign.interactable = game.IsServer && setup;
            _operator.interactable = setup && PlayerIdentity.LocalIdentity != null;
            if (PlayerIdentity.LocalIdentity is { } player)
                _operatorLabel.text = OperatorKit.For(player.SelectedOperator.Value).Name.ToUpperInvariant();

            if (!_creditsShown && game.CampaignCompleted.Value && game.CurrentState.Value == GameState.Lobby)
            {
                _creditsShown = true;
                ExpeditionAbout.Open(_map.transform.parent, true);
            }
        }
    }
}
