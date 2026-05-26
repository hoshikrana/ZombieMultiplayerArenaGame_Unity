using UnityEngine;
using Unity.Netcode;
using System.Collections;

[RequireComponent(typeof(CharacterController))]
public class PlayerStateMachine : NetworkBehaviour
{
    public enum PlayerState { Idle, Walking, Sprinting }

    private Unity.Cinemachine.CinemachineCamera localCinemachine;

    [Header("Player Status")]
    public NetworkVariable<bool> isDead = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    [Header("State Machine")]
    public PlayerState currentState = PlayerState.Idle;

    [Header("Survival Mechanics")]
    public NetworkVariable<int> lives = new NetworkVariable<int>(3, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private Vector3 initialSpawnPosition; 

    [Header("Movement Settings")]
    public float walkSpeed = 3f;
    public float runSpeed = 6f;
    public KeyCode sprintKey = KeyCode.LeftShift;

    [Header("Animation")]
    public Animator animator;

    [Header("Weapon Configurations")]
    public WeaponConfig currentWeapon;
    public Transform firePoint;
    public GameObject muzzleFlashPrefab; 
    public GameObject hitImpactPrefab;   

    [Header("Weapon Stats")]
    public float fireRate = 0.1f; 
    private float nextTimeToFire = 0f; 

    [Header("Ammo Framework")]
    public int maxAmmo = 30;
    public int currentAmmo = 30;
    public float reloadTime = 2f; 
    private bool isReloading = false;

    [Header("Authoritative Network Health")]
    public float maxHealth = 100f;
    
    public readonly NetworkVariable<float> NetworkHealth = new NetworkVariable<float>(
        100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server
    );

    [Header("Aiming & Camera Look")]
    public float bodyRotationOffset = 45f; 
    public Transform mainCameraTransform; 
    public Transform cameraTarget;      

    [Header("IK Settings")]
    public Transform ikTarget;
    
    public override void OnNetworkSpawn()
    {
        if (IsOwner)
        {
            StartCoroutine(InitializePlayerSecurely());
        }
    }

    IEnumerator InitializePlayerSecurely()
    {
        yield return new WaitUntil(() => RoundManager.Instance != null);

        UnityEngine.SceneManagement.Scene mapScene = RoundManager.Instance.gameObject.scene;

        System.Collections.Generic.List<Transform> spawns = new System.Collections.Generic.List<Transform>();
        // FIX: Explicitly using UnityEngine.Object
        foreach (GameObject go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (go.scene == mapScene && go.name.Contains("SpawnPoint")) spawns.Add(go.transform);
        }

        if (spawns.Count > 0)
        {
            Transform chosenSpawn = spawns[UnityEngine.Random.Range(0, spawns.Count)];
            CharacterController cc = GetComponent<CharacterController>();
            
            // YOUR FIX: Setting to false before moving!
            if (cc != null) cc.enabled = false; 
            transform.position = chosenSpawn.position;
            transform.rotation = chosenSpawn.rotation;
            if (cc != null) cc.enabled = true;
        }

        initialSpawnPosition = transform.position; 
        yield return new WaitForSeconds(0.1f); 

        // FIX: Explicitly using UnityEngine.Object
        Camera[] allCameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Camera c in allCameras)
        {
            if (c.gameObject.scene == mapScene && (c.CompareTag("MainCamera") || c.name.Contains("Camera")))
            {
                c.gameObject.SetActive(true); 
                mainCameraTransform = c.transform;
                break;
            }
        }

        // FIX: Explicitly using UnityEngine.Object
        Unity.Cinemachine.CinemachineCamera[] allCinemachines = UnityEngine.Object.FindObjectsByType<Unity.Cinemachine.CinemachineCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var pCam in allCinemachines)
        {
            if (pCam.gameObject.scene == mapScene)
            {
                pCam.gameObject.SetActive(true);
                localCinemachine = pCam;
                if (cameraTarget != null) pCam.Target.TrackingTarget = cameraTarget;
                break;
            }
        }

        if (UIManager.Instance != null)
        {
            UIManager.Instance.UpdateAmmo(currentAmmo, maxAmmo);
            UIManager.Instance.UpdateHealth(NetworkHealth.Value, maxHealth);
        }

        NetworkHealth.OnValueChanged += (oldValue, newValue) => {
            if (UIManager.Instance != null) UIManager.Instance.UpdateHealth(newValue, maxHealth);
        };
    }

    void Update()
    {
        if (!IsOwner) return;

        bool lockCursor = true;

        if (RoundManager.Instance != null)
        {
            var state = RoundManager.Instance.currentState.Value;
            if (state == RoundManager.GameState.WaitingInLobby || state == RoundManager.GameState.MatchWin || state == RoundManager.GameState.MatchLose)
            {
                lockCursor = false;
            }
        }
        else 
        {
            lockCursor = false; // Prevents the mouse from hiding too early!
        }

        if (isDead.Value)
        {
            lockCursor = false;
            if (Input.GetMouseButtonDown(0)) CycleSpectatorCamera();
        }

        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return; 
        }

        HandleShooting();
        HandleIK();

        float x = Input.GetAxisRaw("Horizontal");
        float z = Input.GetAxisRaw("Vertical");
        bool isFiring = Input.GetMouseButton(0);

        bool isMoving = Mathf.Abs(x) > 0.1f || Mathf.Abs(z) > 0.1f;
        bool isTryingToSprint = Input.GetKey(sprintKey);

        if (!isMoving) currentState = PlayerState.Idle;
        else if (isTryingToSprint && !isFiring) currentState = PlayerState.Sprinting;
        else currentState = PlayerState.Walking;

        UpdateAnimations();
    }

    private void UpdateAnimations()
    {
        if (animator == null) return;

        float x = Input.GetAxisRaw("Horizontal");
        float z = Input.GetAxisRaw("Vertical");

        if (currentState == PlayerState.Sprinting)
        {
            x *= 2f; 
            z *= 2f; 
        }

        animator.SetFloat("VelocityX", x, 0.1f, Time.deltaTime);
        animator.SetFloat("VelocityZ", z, 0.1f, Time.deltaTime);
    }

    void HandleShooting()
    {
        if (Cursor.lockState != CursorLockMode.Locked || isReloading) 
        {
            if (animator != null) animator.SetBool("IsShooting", false);
            return;
        }

        if (currentAmmo <= 0)
        {
            if (animator != null) animator.SetBool("IsShooting", false);
            StartCoroutine(Reload()); 
            return;
        }

        if (Input.GetMouseButton(0))
        {
            if (animator != null) animator.SetBool("IsShooting", true);
            
            if (Time.time >= nextTimeToFire)
            {
                nextTimeToFire = Time.time + fireRate;
                ProcessLocalVisuals();
                DetermineCrosshairHit();
            }
        }
        else 
        {
            if (animator != null) animator.SetBool("IsShooting", false);
        }
        
        if (Input.GetKeyDown(KeyCode.R) && currentAmmo < maxAmmo)
        {
            StartCoroutine(Reload());
        }
    }

    void DetermineCrosshairHit()
    {
        if (mainCameraTransform == null) return;
        
        Ray camRay = new Ray(mainCameraTransform.position, mainCameraTransform.forward);
        int layerMask = ~(1 << 2); 

        float currentRange = (currentWeapon != null) ? currentWeapon.weaponRange : 100f;
        float weaponDamage = (currentWeapon != null) ? currentWeapon.damage : 25f;

        if (Physics.Raycast(camRay, out RaycastHit hit, currentRange, layerMask))
        {
            ZombieAI zombie = hit.collider.GetComponentInParent<ZombieAI>();
            if (zombie != null)
            {
                NetworkObject zombieNetObj = zombie.GetComponent<NetworkObject>();
                if (zombieNetObj != null) RequestDamageServerRpc(zombieNetObj.NetworkObjectId, weaponDamage);

                if (IsOwner && UIManager.Instance != null) UIManager.Instance.ShowHitMarker();
            }
            RequestEffectsServerRpc(hit.point, hit.normal);
        }
    }
    
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestDamageServerRpc(ulong targetNetworkId, float damageToApply)
    {
        if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(targetNetworkId, out NetworkObject targetObj))
        {
            ZombieAI zombie = targetObj.GetComponent<ZombieAI>();
            if (zombie != null) zombie.TakeDamageServer(damageToApply); 
        }
    }

    [ServerRpc]
    void RequestEffectsServerRpc(Vector3 hitPoint, Vector3 hitNormal)
    {
        Vector3 mPos = (firePoint != null) ? firePoint.position : transform.position;
        TriggerEffectsClientRpc(hitPoint, hitNormal, mPos);
    }

    [ClientRpc]
    void TriggerEffectsClientRpc(Vector3 hitPoint, Vector3 hitNormal, Vector3 muzzlePos)
    {
        if (IsOwner) return; 

        if (muzzleFlashPrefab != null)
        {
            GameObject flash = Instantiate(muzzleFlashPrefab, muzzlePos, Quaternion.identity);
            Destroy(flash, 0.1f);
        }

        if (hitImpactPrefab != null)
        {
            GameObject impact = Instantiate(hitImpactPrefab, hitPoint, Quaternion.LookRotation(hitNormal));
            Destroy(impact, 2f);
        }
    }

    void ProcessLocalVisuals()
    {
        currentAmmo--;
        if (IsOwner && UIManager.Instance != null) UIManager.Instance.UpdateAmmo(currentAmmo, maxAmmo);

        if (muzzleFlashPrefab != null && firePoint != null)
        {
            GameObject flash = Instantiate(muzzleFlashPrefab, firePoint.position, firePoint.rotation);
            Destroy(flash, 0.1f);
        }
    }

    public void TakePlayerDamage(float amount)
    {
        if (!IsServer || isDead.Value) return;

        NetworkHealth.Value = Mathf.Max(0f, NetworkHealth.Value - amount);
        
        if (NetworkHealth.Value <= 0f) 
        {
            isDead.Value = true;
            lives.Value--; 
            
            TriggerDeathClientRpc(lives.Value);

            if (lives.Value <= 0 && RoundManager.Instance != null)
            {
                RoundManager.Instance.CheckForTotalLoss();
            }
        }
    }

    [ClientRpc]
    public void TriggerDeathClientRpc(int livesLeft)
    {
        // 1. Disable Movement
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        // 2. Hide the visual model (assuming the model is a child object named "Model" or similar)
        // If your model has a different name, replace "Model" with the name of your child object
        Transform model = transform.Find("Model"); 
        if (model != null) model.gameObject.SetActive(false);
        else GetComponentInChildren<Renderer>().enabled = false; // Fallback if no child named Model

        // 3. Disable Animator to stop 'Die' parameter errors
        if (animator != null) animator.enabled = false;

        if (IsOwner && MatchUIManager.Instance != null)
        {
            MatchUIManager.Instance.ShowDeathUI(livesLeft > 0);
        }
    }

    void RespawnPlayerServer()
    {
        if (!IsServer) return;
        NetworkHealth.Value = maxHealth;
        isDead.Value = false;
        TriggerReviveClientRpc(initialSpawnPosition);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestManualReviveServerRpc()
    {
        if (isDead.Value && lives.Value >= 0) 
        {
            NetworkHealth.Value = maxHealth;
            isDead.Value = false;
            TriggerReviveClientRpc(initialSpawnPosition);
        }
    }

    [ClientRpc]
    public void TriggerReviveClientRpc(Vector3 spawnPos)
    {
        // 1. Move the player back to a valid position
        transform.position = spawnPos;
        transform.rotation = Quaternion.identity;

        // 2. Re-enable Visuals
        Transform model = transform.Find("Model");
        if (model != null) model.gameObject.SetActive(true);
        else GetComponentInChildren<Renderer>().enabled = false;

        // 3. Re-enable Controls
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = true;
        if (animator != null) animator.enabled = true;

        if (IsOwner)
        {
            if (localCinemachine != null) localCinemachine.Target.TrackingTarget = this.cameraTarget;
            if (MatchUIManager.Instance != null) MatchUIManager.Instance.HideDeathUI();
        }
    }

    public void ResetPlayerForNewMatch()
    {
        if (!IsServer) return;
        lives.Value = 3;
        RespawnPlayerServer();
    }

    void HandleIK()
    {
        if (ikTarget == null || mainCameraTransform == null) return;
        Camera mainCam = mainCameraTransform.GetComponent<Camera>();
        if (mainCam == null) return;

        int layerMask = ~(1 << 2); 
        Ray camRay = mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        
        ikTarget.position = Physics.Raycast(camRay, out RaycastHit hit, 100f, layerMask) ? hit.point : camRay.GetPoint(100f);
    }
    
    IEnumerator Reload()
    {
        isReloading = true;
        if (animator != null) animator.SetBool("IsShooting", false); 
        yield return new WaitForSeconds(reloadTime);
        currentAmmo = maxAmmo;
        
        if (IsOwner && UIManager.Instance != null) UIManager.Instance.UpdateAmmo(currentAmmo, maxAmmo);
        
        isReloading = false;
    }

    void CycleSpectatorCamera()
    {
        if (localCinemachine == null) return;

        // FIX: Explicitly using UnityEngine.Object
        PlayerStateMachine[] allPlayers = UnityEngine.Object.FindObjectsByType<PlayerStateMachine>(FindObjectsSortMode.None);
        System.Collections.Generic.List<PlayerStateMachine> alivePlayers = new System.Collections.Generic.List<PlayerStateMachine>();

        foreach (var p in allPlayers)
        {
            if (!p.isDead.Value) alivePlayers.Add(p);
        }

        if (alivePlayers.Count > 0)
        {
            int randomIndex = UnityEngine.Random.Range(0, alivePlayers.Count);
            localCinemachine.Target.TrackingTarget = alivePlayers[randomIndex].cameraTarget;
        }
        else
        {
            localCinemachine.Target.TrackingTarget = this.cameraTarget;
        }
    }
}