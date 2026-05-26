using UnityEngine;
using Unity.Netcode;
using Unity.Cinemachine; 

public class PlayerCameraSetup : NetworkBehaviour
{
    public Transform cameraFollowPoint; 

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        // MULTIPLAYER PLAY MODE FIX: 
        // We must specifically find the camera in OUR cloned scene, not the Host's scene!
        CinemachineCamera myCam = null;
        var allCams = Object.FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        
        foreach (var cam in allCams)
        {
            if (cam.gameObject.scene == this.gameObject.scene)
            {
                myCam = cam;
                break;
            }
        }

        if (myCam != null)
        {
            if (cameraFollowPoint != null)
            {
                myCam.Target.TrackingTarget = cameraFollowPoint;
            }
            else
            {
                PlayerStateMachine stateMachine = GetComponent<PlayerStateMachine>();
                if (stateMachine != null && stateMachine.cameraTarget != null)
                {
                    myCam.Target.TrackingTarget = stateMachine.cameraTarget;
                }
            }
        }

        // Prevent getting stuck by randomizing the spawn position slightly
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) 
        {
            cc.enabled = false; 
            transform.position = new Vector3(Random.Range(-4f, 4f), 2f, Random.Range(-4f, 4f));
            cc.enabled = true;  
        }
    }
}