using UnityEngine;
using Unity.Netcode;

public class ZombieSpawner : NetworkBehaviour
{
    public static ZombieSpawner Instance 
    {
        get 
        {
            if (NetworkManager.Singleton == null) return null;
            // FIX: Explicitly using UnityEngine.Object
            var all = UnityEngine.Object.FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None);
            foreach (var zs in all)
            {
                if (zs.NetworkManager == NetworkManager.Singleton) return zs;
            }
            return all.Length > 0 ? all[0] : null;
        }
    }

    [Header("Spawn Locations")]
    public Transform[] spawnPoints;

    [Header("Zombie Prefabs")]
    public GameObject sprinterPrefab;
    public GameObject spitterPrefab;
    public GameObject tankPrefab;

    [Header("Horde Settings")]
    public int maxZombiesOnMap = 15; 
    public float baseSpawnDelay = 4.0f; 
    
    public NetworkVariable<int> activeZombies = new NetworkVariable<int>(0);
    private float nextSpawnTime;

    void Update()
    {
        if (!IsServer) return;
        if (RoundManager.Instance == null || RoundManager.Instance.currentState.Value != RoundManager.GameState.SurvivalActive) return;

        if (activeZombies.Value < maxZombiesOnMap && Time.time >= nextSpawnTime)
        {
            SpawnRandomZombie();
            
            float timeRatio = RoundManager.Instance.timeRemaining.Value / RoundManager.Instance.survivalTime;
            float currentDelay = Mathf.Lerp(1.0f, baseSpawnDelay, timeRatio); 
            
            nextSpawnTime = Time.time + currentDelay;
        }
    }

    void SpawnRandomZombie()
    {
        if (spawnPoints == null || spawnPoints.Length == 0) return;

        Transform spawnPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];

        float chance = Random.value;
        GameObject prefabToSpawn = sprinterPrefab;

        if (chance > 0.90f && tankPrefab != null) prefabToSpawn = tankPrefab; 
        else if (chance > 0.65f && spitterPrefab != null) prefabToSpawn = spitterPrefab; 

        if (prefabToSpawn == null) return;

        GameObject zombie = Instantiate(prefabToSpawn, spawnPoint.position, spawnPoint.rotation);
        NetworkObject netObj = zombie.GetComponent<NetworkObject>();
        
        if (netObj != null)
        {
            netObj.Spawn();
            activeZombies.Value++;
        }
    }

    public void ReportZombieDeath()
    {
        if (!IsServer) return;
        activeZombies.Value--;
        if (activeZombies.Value < 0) activeZombies.Value = 0;
    }
    
    public void ClearAllZombiesServer()
    {
        if (!IsServer) return;
        // FIX: Explicitly using UnityEngine.Object
        ZombieAI[] allZombies = UnityEngine.Object.FindObjectsByType<ZombieAI>(FindObjectsSortMode.None);
        foreach (ZombieAI z in allZombies)
        {
            if (z.NetworkObject != null && z.NetworkObject.IsSpawned) z.NetworkObject.Despawn(true);
        }
        activeZombies.Value = 0;
    }
}