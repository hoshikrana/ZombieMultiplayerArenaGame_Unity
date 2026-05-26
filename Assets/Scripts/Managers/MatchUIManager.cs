using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;
using System;

public class MatchUIManager : MonoBehaviour
{
    public static MatchUIManager Instance 
    {
        get 
        {
            if (RoundManager.Instance == null) return null;
            // FIX: Explicitly using UnityEngine.Object so the compiler doesn't panic
            var all = UnityEngine.Object.FindObjectsByType<MatchUIManager>(FindObjectsSortMode.None);
            foreach (var ui in all)
            {
                if (ui.gameObject.scene == RoundManager.Instance.gameObject.scene) return ui;
            }
            return all.Length > 0 ? all[0] : null;
        }
    }

    [Header("Lobby Elements")]
    public GameObject lobbyPanel;
    public Button startMatchButton;

    [Header("HUD Elements")]
    public GameObject hudPanel;
    public TextMeshProUGUI roundText;
    public TextMeshProUGUI timerText;
    public TextMeshProUGUI phaseText;

    [Header("End Game Elements")]
    public GameObject matchOverPanel;
    public TextMeshProUGUI resultText;
    public Button replayButton;
    public Button quitButton;

    [Header("Spectator & Death Elements")]
    public GameObject deathOverlayPanel;
    public Button reviveButton;
    public TextMeshProUGUI spectatorText;

    void Start()
    {
        if (startMatchButton != null) startMatchButton.onClick.AddListener(OnStartButtonClicked);
        if (replayButton != null) replayButton.onClick.AddListener(OnReplayButtonClicked); 
        if (quitButton != null) quitButton.onClick.AddListener(OnQuitButtonClicked);
        if (reviveButton != null) reviveButton.onClick.AddListener(OnReviveButtonClicked);

        SwitchToPanel(lobbyPanel);
        Invoke(nameof(SubscribeToNetworkEvents), 0.5f);

        if (roundText != null) roundText.text = "SURVIVAL MODE";
    }

    void SubscribeToNetworkEvents()
    {
        if (RoundManager.Instance == null)
        {
            Invoke(nameof(SubscribeToNetworkEvents), 0.5f);
            return;
        }

        RoundManager.Instance.currentState.OnValueChanged += HandleGameStateChanged;
        RoundManager.Instance.timeRemaining.OnValueChanged += UpdateTimerUI;
        RoundManager.Instance.playersReady.OnValueChanged += UpdateReadyUI;
        RoundManager.Instance.totalPlayers.OnValueChanged += UpdateReadyUI;

        HandleGameStateChanged(RoundManager.GameState.WaitingInLobby, RoundManager.Instance.currentState.Value);
    }

    private void UpdateReadyUI(int oldVal, int newVal)
    {
        if (RoundManager.Instance != null && RoundManager.Instance.currentState.Value == RoundManager.GameState.WaitingInLobby)
        {
            if (startMatchButton != null)
            {
                int total = RoundManager.Instance.totalPlayers.Value;
                int ready = RoundManager.Instance.playersReady.Value;
                int minRequired = RoundManager.Instance.minimumPlayersToStart;

                if (total < minRequired)
                {
                    startMatchButton.interactable = false;
                    startMatchButton.GetComponentInChildren<TextMeshProUGUI>().text = $"WAITING FOR SQUAD\n<size=20>({total} / {minRequired} CONNECTED)</size>";
                }
                else 
                {
                    startMatchButton.interactable = true; 
                    startMatchButton.GetComponentInChildren<TextMeshProUGUI>().text = $"READY UP\n<size=20>({ready} / {total} READY)</size>";
                }
            }
        }
    }

    private void HandleGameStateChanged(RoundManager.GameState oldState, RoundManager.GameState newState)
    {
        switch (newState)
        {
            case RoundManager.GameState.WaitingInLobby:
                SwitchToPanel(lobbyPanel);
                if (startMatchButton != null) startMatchButton.interactable = true;
                UpdateReadyUI(0, 0); 
                break;

            case RoundManager.GameState.PreMatchCountdown:
                SwitchToPanel(hudPanel);
                if (phaseText != null) 
                {
                    phaseText.text = "GET READY...";
                    phaseText.color = ColorUtility.TryParseHtmlString("#F2C94C", out Color yellow) ? yellow : Color.yellow;
                }
                break;

            case RoundManager.GameState.SurvivalActive:
                SwitchToPanel(hudPanel);
                if (phaseText != null)
                {
                    phaseText.text = "SURVIVE";
                    phaseText.color = ColorUtility.TryParseHtmlString("#EB5757", out Color red) ? red : Color.red;
                }
                break;

            case RoundManager.GameState.MatchWin:
            case RoundManager.GameState.MatchLose:
                SwitchToPanel(matchOverPanel);
                if (resultText != null)
                {
                    if (newState == RoundManager.GameState.MatchWin)
                    {
                        resultText.text = "SURVIVAL COMPLETE\n<size=40>Extraction Imminent</size>";
                        resultText.color = Color.green;
                    }
                    else
                    {
                        resultText.text = "SQUAD ELIMINATED\n<size=40>0 Lives Remaining</size>";
                        resultText.color = Color.red;
                    }
                }
                break;
        }
    }

    private void UpdateTimerUI(float oldTime, float newTime)
    {
        if (timerText == null) return;
        TimeSpan timeSpan = TimeSpan.FromSeconds(Mathf.Max(0, newTime)); 
        timerText.text = string.Format("{0:D2}:{1:D2}", timeSpan.Minutes, timeSpan.Seconds);
    }

    public void OnStartButtonClicked()
    {
        if (NetworkManager.Singleton == null || (!NetworkManager.Singleton.IsServer && !NetworkManager.Singleton.IsClient)) return;

        if (startMatchButton != null)
        {
            startMatchButton.GetComponentInChildren<TextMeshProUGUI>().text = "WAITING...";
            startMatchButton.interactable = false; 
        }

        if (RoundManager.Instance != null) RoundManager.Instance.PlayerReadyServerRpc(NetworkManager.Singleton.LocalClientId);
    }

    public void ShowDeathUI(bool hasLivesRemaining)
    {
        if (deathOverlayPanel != null) deathOverlayPanel.SetActive(true);
        if (reviveButton != null) reviveButton.gameObject.SetActive(hasLivesRemaining);
    }

    public void HideDeathUI()
    {
        if (deathOverlayPanel != null) deathOverlayPanel.SetActive(false);
    }

    public void OnReviveButtonClicked()
    {
        if (NetworkManager.Singleton.LocalClient.PlayerObject != null)
        {
            var player = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerStateMachine>();
            if (player != null) player.RequestManualReviveServerRpc();
        }
    }

    public void OnReplayButtonClicked()
    {
        if (RoundManager.Instance != null && NetworkManager.Singleton.IsServer)
        {
            RoundManager.Instance.RequestReplayMatchServerRpc();
        }
    }

    public void OnQuitButtonClicked()
    {
        #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
        #else
        Application.Quit();
        #endif
    }

    private void SwitchToPanel(GameObject activePanel)
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (hudPanel != null) hudPanel.SetActive(false);
        if (matchOverPanel != null) matchOverPanel.SetActive(false);

        if (activePanel != null) activePanel.SetActive(true);
    }

    void OnDestroy()
    {
        if (RoundManager.Instance != null)
        {
            RoundManager.Instance.currentState.OnValueChanged -= HandleGameStateChanged;
            RoundManager.Instance.timeRemaining.OnValueChanged -= UpdateTimerUI;
            RoundManager.Instance.playersReady.OnValueChanged -= UpdateReadyUI;
            RoundManager.Instance.totalPlayers.OnValueChanged -= UpdateReadyUI;
        }
    }
}