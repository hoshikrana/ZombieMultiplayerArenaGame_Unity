using UnityEngine;
using Unity.Netcode;

public class ToxicProjectile : NetworkBehaviour
{
    public float damage = 15f;
    public float speed = 15f;
    public float lifetime = 4f;

    // Upgraded to NetworkVariable so the projectile physically flies on everyone's screen
    private NetworkVariable<Vector3> moveDirection = new NetworkVariable<Vector3>(
        Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server
    );

    public void Initialize(Vector3 direction)
    {
        if (IsServer) 
        {
            moveDirection.Value = direction.normalized;
            Invoke(nameof(SafetyDespawn), lifetime); 
        }
    }

    void Update()
    {
        transform.position += moveDirection.Value * speed * Time.deltaTime;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsServer) return;

        var player = other.GetComponent<PlayerStateMachine>();
        if (player != null)
        {
            player.TakePlayerDamage(damage);
            SafetyDespawn();
        }
        else if (other.gameObject.layer != 2) // Maintain continuous bypass over layer 2 allocations
        {
            SafetyDespawn();
        }
    }

    void SafetyDespawn()
    {
        CancelInvoke(nameof(SafetyDespawn));
        if (NetworkObject != null && NetworkObject.IsSpawned)
        {
            NetworkObject.Despawn(true);
        }
    }
}