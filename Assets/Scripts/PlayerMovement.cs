using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerStateMachine))]
public class PlayerMovement : NetworkBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 5f;
    public float gravity = -9.81f;
    
    [Header("Look Settings")]
    public float mouseSensitivity = 2f;

    public float turnSmoothTime = 0.1f;
    private float turnSmoothVelocity;

    private CharacterController controller;
    private PlayerStateMachine stateMachine;
    private Vector3 velocity;
    private float verticalLookRotation;

    public Transform cameraTarget;

    void Start()
    {
        if (!IsOwner) return;
        controller = GetComponent<CharacterController>();
        stateMachine = GetComponent<PlayerStateMachine>();
    }

    void Update()
    {
        if (!IsOwner) return;

        if (stateMachine != null && stateMachine.isDead.Value) return;

        if (RoundManager.Instance != null)
        {
            var state = RoundManager.Instance.currentState.Value;
            if (state == RoundManager.GameState.WaitingInLobby || 
                state == RoundManager.GameState.MatchWin || 
                state == RoundManager.GameState.MatchLose)
            {
                return; 
            }
        }

        HandleMouseLook();
        HandleMovement();
        HandleGravity();
    }

    void HandleMouseLook()
    {
        float mouseX = Input.GetAxisRaw("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxisRaw("Mouse Y") * mouseSensitivity;

        verticalLookRotation -= mouseY;
        verticalLookRotation = Mathf.Clamp(verticalLookRotation, -50f, 70f);
        
        if (cameraTarget != null)
        {
           cameraTarget.localRotation = Quaternion.Euler(verticalLookRotation, 0f, 0f);
        }

        if (stateMachine != null && stateMachine.mainCameraTransform != null)
        {
            float x = Input.GetAxisRaw("Horizontal");
            float z = Input.GetAxisRaw("Vertical");
            bool isFiring = Input.GetMouseButton(0);

            if (x != 0 || z != 0 || isFiring)
            {
                float targetAngle = stateMachine.mainCameraTransform.eulerAngles.y + stateMachine.bodyRotationOffset;
                float angle = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetAngle, ref turnSmoothVelocity, turnSmoothTime);
                transform.rotation = Quaternion.Euler(0f, angle, 0f);
            }
        }
    }

    void HandleMovement()
    {
        float x = Input.GetAxisRaw("Horizontal");
        float z = Input.GetAxisRaw("Vertical");

        float currentSpeed = moveSpeed;
        if (stateMachine != null)
        {
            if (stateMachine.currentState == PlayerStateMachine.PlayerState.Sprinting)
                currentSpeed = stateMachine.runSpeed;
            else if (stateMachine.currentState == PlayerStateMachine.PlayerState.Walking)
                currentSpeed = stateMachine.walkSpeed;
            else
                currentSpeed = 0f;
        }

        Vector3 forward = transform.forward;
        Vector3 right = transform.right;

        if (stateMachine != null && stateMachine.mainCameraTransform != null)
        {
            forward = stateMachine.mainCameraTransform.forward;
            right = stateMachine.mainCameraTransform.right;
        }

        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 moveDir = right * x + forward * z;
        if (moveDir.magnitude > 0.1f && controller.enabled)
        {
            controller.Move(moveDir.normalized * currentSpeed * Time.deltaTime);
        }
    }

    void HandleGravity()
    {
        if (!controller.enabled) return;

        if (controller.isGrounded && velocity.y < 0)
        {
            velocity.y = -2f; 
        }

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}