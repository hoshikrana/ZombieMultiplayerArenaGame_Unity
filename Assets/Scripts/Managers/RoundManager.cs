using UnityEngine;
using Unity.Netcode;

public class RoundManager : NetworkBehaviour
{
    public static RoundManager Instance 
    {
        get 
        {
            if (NetworkManager.Singleton == null) return null;
            // FIX: Explicitly using UnityEngine.Object
            var all = UnityEngine.Object.FindObjectsByType<RoundManager>(FindObjectsSortMode.None);
            foreach (var rm in all)
            {
                if (rm.NetworkManager == NetworkManager.Singleton) return rm;
            }
            return all.Length > 0 ? all[0] : null;
        }
    }

    public enum GameState { WaitingInLobby, PreMatchCountdown, SurvivalActive, MatchWin, MatchLose }

    [Header("Match Settings")]
    public float survivalTime = 120f; 
    public float preMatchTime = 5f;   
    public int minimumPlayersToStart = 2; 

    [Header("Live Networked Data")]
    public NetworkVariable<GameState> currentState = new NetworkVariable<GameState>(GameState.WaitingInLobby);
    public NetworkVariable<float> timeRemaining = new NetworkVariable<float>(0f);
    public NetworkVariable<int> playersReady = new NetworkVariable<int>(0);
    public NetworkVariable<int> totalPlayers = new NetworkVariable<int>(0); 

    private System.Collections.Generic.HashSet<ulong> readyClients = new System.Collections.Generic.HashSet<ulong>();

    void Update()
    {
        if (!IsServer) return;

        if (currentState.Value == GameState.WaitingInLobby)
        {
            totalPlayers.Value = NetworkManager.Singleton.ConnectedClientsIds.Count;
        }
        else if (currentState.Value == GameState.PreMatchCountdown)
        {
            timeRemaining.Value -= Time.deltaTime;
            if (timeRemaining.Value <= 0) 
            {
                currentState.Value = GameState.SurvivalActive;
                timeRemaining.Value = survivalTime;
            }
        }
        else if (currentState.Value == GameState.SurvivalActive)
        {
            timeRemaining.Value -= Time.deltaTime;
            if (timeRemaining.Value <= 0) 
            {
                currentState.Value = GameState.MatchWin;
            }
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void PlayerReadyServerRpc(ulong clientId)
    {
        if (currentState.Value != GameState.WaitingInLobby) return;

        readyClients.Add(clientId);
        playersReady.Value = readyClients.Count;

        if (playersReady.Value >= totalPlayers.Value && totalPlayers.Value >= minimumPlayersToStart)
        {
            currentState.Value = GameState.PreMatchCountdown;
            timeRemaining.Value = preMatchTime;
        }
    }

    public void CheckForTotalLoss()
    {
        if (!IsServer || currentState.Value != GameState.SurvivalActive) return;

        bool anyoneAlive = false;
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            PlayerStateMachine player = client.PlayerObject.GetComponent<PlayerStateMachine>();
            if (player != null && (!player.isDead.Value || player.lives.Value > 0))
            {
                anyoneAlive = true;
                break;
            }
        }

        if (!anyoneAlive)
        {
            currentState.Value = GameState.MatchLose;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestReplayMatchServerRpc()
    {
        readyClients.Clear();
        playersReady.Value = 0;
        currentState.Value = GameState.WaitingInLobby;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            PlayerStateMachine player = client.PlayerObject.GetComponent<PlayerStateMachine>();
            if (player != null) player.ResetPlayerForNewMatch();
        }

        if (ZombieSpawner.Instance != null) ZombieSpawner.Instance.ClearAllZombiesServer();
    }
}