using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(NetworkObject))]
public class ZombieAI : NetworkBehaviour
{
    public enum ZombieType { Sprinter, Spitter, Tank }

    private Vector3 initialSpawnPos;

    [Header("Zombie Profile Strategy")]
    public ZombieType zombieType = ZombieType.Sprinter;

    private readonly NetworkVariable<float> currentHealth = new NetworkVariable<float>(
        100f, 
        NetworkVariableReadPermission.Everyone, 
        NetworkVariableWritePermission.Server
    );
    
    [Header("Chasing Framework Mechanics")]
    public float chaseUpdateRate = 0.2f; 
    public Animator animator; 
    private NavMeshAgent agent;
    private Transform targetPlayer;
    private PlayerStateMachine targetPlayerScript;

    [Header("Ranged Asset Hooks")]
    public GameObject projectilePrefab; 
    public Transform mouthFirePoint;     
    public float rangedAttackRange = 10f;

    private float nextAttackTime = 0f;
    private float baseSpeed = 3.5f;
    private float attackCooldown = 1.5f;
    private float attackDamage = 15f;
    private float attackRange = 1.8f;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    void Start()
    {
        initialSpawnPos = transform.position; 
        ConfigureZombieProfile();
        // FORCE SNAP TO GROUND ON START
        SnapToGround();
    }

    void SnapToGround()
    {
        RaycastHit hit;
        // Raycast down from slightly above the tank to find the floor
        if (Physics.Raycast(transform.position + Vector3.up * 2, Vector3.down, out hit, 10f, LayerMask.GetMask("Default", "Ground")))
        {
            transform.position = hit.point;
            if (agent != null) agent.Warp(hit.point);
        }
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            currentHealth.Value = GetProfileMaxHealth();
            InvokeRepeating(nameof(FindAndChaseClosestPlayer), 0.5f, chaseUpdateRate);
        }
        
        currentHealth.OnValueChanged += OnHealthStateEvaluated;
    }

    public override void OnNetworkDespawn()
    {
        currentHealth.OnValueChanged -= OnHealthStateEvaluated;
    }

    void Update()
    {
        if (!IsServer) return;

        if (RoundManager.Instance != null && RoundManager.Instance.currentState.Value != RoundManager.GameState.SurvivalActive)
        {
            if (agent.isOnNavMesh) 
            {
                agent.isStopped = true;
                agent.ResetPath(); 
            }
            if (animator != null) animator.SetFloat("Speed", 0f);
            return; 
        }

        if (agent.isOnNavMesh && agent.isStopped)
        {
            agent.isStopped = false;
        }

        if (targetPlayer == null)
        {
            if (animator != null) animator.SetFloat("Speed", 0f);
            return;
        }

        if (animator != null)
        {
            animator.SetFloat("Speed", agent.velocity.magnitude);
        }

        float distanceToPlayer = Vector3.Distance(transform.position, targetPlayer.position);

        if (zombieType == ZombieType.Sprinter)
        {
            if (distanceToPlayer <= 10f && distanceToPlayer > attackRange)
                agent.speed = baseSpeed * 2f; 
            else
                agent.speed = baseSpeed;
        }

        if (Time.time >= nextAttackTime)
        {
            if (zombieType == ZombieType.Spitter && distanceToPlayer <= rangedAttackRange && distanceToPlayer > attackRange)
            {
                ExecuteRangedAttack();
            }
            else if (distanceToPlayer <= attackRange)
            {
                ExecuteMeleeAttack();
            }
        }
    }

    void ConfigureZombieProfile()
    {
        switch (zombieType)
        {
            case ZombieType.Sprinter:
                baseSpeed = 3f; attackRange = 1.8f; attackCooldown = 1.2f; attackDamage = 10f;
                agent.baseOffset = 0f; // Standard
                break;
            case ZombieType.Spitter:
                baseSpeed = 2.5f; attackRange = 1.8f; attackCooldown = 2.0f; attackDamage = 8f;
                agent.baseOffset = 0f; // Standard
                break;
            case ZombieType.Tank:
                baseSpeed = 1.8f; attackRange = 2.3f; attackCooldown = 2.2f; attackDamage = 35f;
                agent.baseOffset = 1.2f; // RAISE THE TANK UP SO IT DOESN'T CLIP
                break;
        }

        if (agent != null)
        {
            agent.speed = baseSpeed;
            agent.stoppingDistance = (zombieType == ZombieType.Spitter) ? 6f : attackRange - 0.2f;
        }
    }

    float GetProfileMaxHealth()
    {
        return zombieType switch { ZombieType.Tank => 250f, ZombieType.Spitter => 40f, _ => 60f };
    }

    void FindAndChaseClosestPlayer()
    {
        if (RoundManager.Instance != null && RoundManager.Instance.currentState.Value != RoundManager.GameState.SurvivalActive) return;

        GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
        float closestDistance = Mathf.Infinity;
        targetPlayer = null;
        targetPlayerScript = null;

        foreach (GameObject player in players)
        {
            if (player == null) continue;
            
            var netObj = player.GetComponent<NetworkObject>();
            if (netObj != null && netObj.IsSpawned)
            {
                var pScript = player.GetComponent<PlayerStateMachine>();
                if (pScript != null && pScript.isDead.Value) continue; 

                float distance = Vector3.Distance(transform.position, player.transform.position);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    targetPlayer = player.transform;
                    targetPlayerScript = pScript;
                }
            }
        }

        if (targetPlayer != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.SetDestination(targetPlayer.position);
        }
    }

    void ExecuteMeleeAttack()
    {
        nextAttackTime = Time.time + attackCooldown;
        if (animator != null) animator.SetTrigger("Attack"); 
        
        if (targetPlayerScript != null)
        {
            targetPlayerScript.TakePlayerDamage(attackDamage);
        }
    }

    void ExecuteRangedAttack()
    {
        nextAttackTime = Time.time + attackCooldown;
        if (projectilePrefab == null) return;

        Transform firePoint = (mouthFirePoint != null) ? mouthFirePoint : transform;
        Vector3 directionToPlayer = (targetPlayer.position + Vector3.up - firePoint.position).normalized;

        GameObject proj = Instantiate(projectilePrefab, firePoint.position, Quaternion.LookRotation(directionToPlayer));
        var netProj = proj.GetComponent<NetworkObject>();
        if (netProj != null) netProj.Spawn();

        var tProj = proj.GetComponent<ToxicProjectile>();
        if (tProj != null) tProj.Initialize(directionToPlayer);

        if (animator != null) animator.SetTrigger("Attack"); 
    }

    public void TakeDamageServer(float amount)
    {
        if (!IsServer) return;
        currentHealth.Value -= amount;
    }

    private void OnHealthStateEvaluated(float previousValue, float newValue)
    {
        if (newValue <= 0f && previousValue > 0f)
        {
            if (animator != null) animator.SetTrigger("Die"); 
            
            if (UIManager.Instance != null) UIManager.Instance.AddKill();
            
            if (IsServer) Invoke(nameof(ExecuteDeathPipeline), 0.15f); 
        }
    }

    void ExecuteDeathPipeline()
    {
        if (!IsServer) return;
        if (NetworkObject != null && NetworkObject.IsSpawned) NetworkObject.Despawn(true); 
    }

    public void ResetToSpawnServer()
    {
        if (!IsServer) return;
        
        currentHealth.Value = GetProfileMaxHealth();
        targetPlayer = null;
        targetPlayerScript = null;

        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
            agent.Warp(initialSpawnPos); 
        }
        else
        {
            transform.position = initialSpawnPos;
        }

        if (animator != null)
        {
            animator.Rebind(); 
            animator.SetFloat("Speed", 0f);
        }
    }
}