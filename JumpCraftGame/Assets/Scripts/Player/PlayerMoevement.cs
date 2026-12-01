using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

public class PlayerMovement : MonoBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 8f;
    public float jumpForce = 12f;

    [Header("Traction")]
    [Tooltip("How fast the wizard reaches walking speed on solid ground (units/s^2). High, so control stays snappy.")]
    public float groundAcceleration = 90f;
    [Tooltip("Steering in the air (units/s^2).")]
    public float airAcceleration = 45f;
    [Tooltip("Traction on frost and ice (units/s^2). Low, so the wizard slides and overshoots.")]
    public float iceAcceleration = 7f;
    [Tooltip("How fast solid ground stops a shove from wind or a blast (fraction per second). Ice doesn't.")]
    public float groundDriftDamping = 7f;
    [Tooltip("Lift from wind and updrafts stops adding upward speed past this (units/s).")]
    public float maxLiftSpeed = 9f;

    private Rigidbody2D rb;
    private WizardAnimator wizard;
    private WandShooter shooter;
    private PlayerHealth health;
    private bool isGrounded = true;
    private float moveInput;
    private bool jumpQueued;
    private float walkVelocity;
    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private bool wasGrounded = true;
    private float fallSpeed;    // fastest downward speed since leaving the ground, for the landing sound

    public bool IsGrounded => isGrounded;

    [Header("Player Assignment")]
    [Tooltip("Check this if this script instance represents Player 2.")]
    public bool isPlayerTwo = false;

    [Header("Controls Setup")]
    [Tooltip("Check this box on Player 2's script component so they use Arrow Keys instead of WASD (if using keyboard)")]
    public bool useArrowKeys = false;

    [Header("Controller Setup (PS4 / Xbox)")]
    [Tooltip("Check this to use a connected Gamepad instead of keyboard keys for this player.")]
    public bool useGamepad = false;

    [Tooltip("0 for the first plugged-in controller, 1 for the second controller.")]
    public int gamepadIndex = 0;

    private static List<PlayerMovement> activePlayers = new List<PlayerMovement>();
    private static bool isLoadingGameOver = false;

    private bool IsSinglePlayerHybridP1 =>
        !isPlayerTwo && !GameModeManager.IsMultiplayer && Gamepad.all.Count == 1;

    private void OnEnable()
    {
        // Reset the game-over flag when a new set of players becomes active.
        if (activePlayers.Count == 0)
        {
            isLoadingGameOver = false;
        }

        if (!activePlayers.Contains(this))
        {
            activePlayers.Add(this);
        }
    }

    private void OnDisable()
    {
        activePlayers.Remove(this);
    }

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        wizard = GetComponent<WizardAnimator>();
        shooter = GetComponent<WandShooter>();
        health = GetComponent<PlayerHealth>();

        var slippery = new PhysicsMaterial2D("PlayerNoFriction")
        {
            friction = 0f,
            bounciness = 0f
        };

        foreach (var playerCollider in GetComponents<Collider2D>())
        {
            playerCollider.sharedMaterial = slippery;
        }

        // --- AUTOMATIC CONTROLLER & PLAYER ASSIGNMENT LOGIC ---
        int controllerCount = Gamepad.all.Count;

        if (controllerCount == 0)
        {
            // 0 Controllers: Player 1 uses keyboard, Player 2 uses arrow keys.
            if (!isPlayerTwo)
            {
                useGamepad = false;
                useArrowKeys = false;
            }
            else
            {
                useGamepad = false;
                useArrowKeys = true;
            }
        }
        else if (controllerCount == 1)
        {
            // 1 Controller:
            // - Single-Player P1: enables gamepad 0 while also allowing keyboard/mouse in Update().
            // - Multiplayer: Player 1 uses keyboard, Player 2 uses Gamepad 0.
            if (!isPlayerTwo)
            {
                if (!GameModeManager.IsMultiplayer)
                {
                    useGamepad = true;
                    gamepadIndex = 0;
                    useArrowKeys = false;
                }
                else
                {
                    useGamepad = false;
                    useArrowKeys = false;
                }
            }
            else
            {
                useGamepad = true;
                gamepadIndex = 0;
            }
        }
        else
        {
            // 2 or more Controllers: Player 1 uses Gamepad 0, Player 2 uses Gamepad 1.
            if (!isPlayerTwo)
            {
                useGamepad = true;
                gamepadIndex = 0;
            }
            else
            {
                useGamepad = true;
                gamepadIndex = 1;
            }
        }
    }

    void Update()
    {
        // Check whether all players have died.
        CheckAllPlayersDead();

        // Do not allow a dead player to move.
        if (health != null && health.IsDead)
        {
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }

            return;
        }

        if (rb == null)
            return;

        float moveInput = 0f;
        bool jumpPressed = false;
        bool attackPressed = false;

        // --- GAMEPAD INPUT ---
        if (useGamepad)
        {
            Gamepad pad = null;

            if (Gamepad.all.Count > gamepadIndex)
            {
                pad = Gamepad.all[gamepadIndex];
            }
            else if (Gamepad.current != null)
            {
                pad = Gamepad.current;
            }

            if (pad != null)
            {
                float stickX = pad.leftStick.x.ReadValue();

                if (Mathf.Abs(stickX) >= 0.2f)
                {
                    moveInput = Mathf.Sign(stickX);
                }

                if (pad.buttonSouth.wasPressedThisFrame)
                {
                    jumpPressed = true;
                }

                if (pad.rightTrigger.wasPressedThisFrame)
                {
                    attackPressed = true;
                }
            }
        }

        // --- KEYBOARD INPUT (Primary or Hybrid Single-Player P1) ---
        if (!useGamepad || IsSinglePlayerHybridP1)
        {
            if (Keyboard.current != null)
            {
                if (useArrowKeys)
                {
                    if (Keyboard.current.leftArrowKey.isPressed)
                        moveInput = -1f;

                    if (Keyboard.current.rightArrowKey.isPressed)
                        moveInput = 1f;

                    if (Keyboard.current.upArrowKey.wasPressedThisFrame)
                        jumpPressed = true;
                }
                else
                {
                    if (Keyboard.current.aKey.isPressed)
                        moveInput = -1f;

                    if (Keyboard.current.dKey.isPressed)
                        moveInput = 1f;

                    if (Keyboard.current.wKey.wasPressedThisFrame)
                        jumpPressed = true;
                }

                bool clickedWorld =
                    Mouse.current != null &&
                    Mouse.current.leftButton.wasPressedThisFrame &&
                    (EventSystem.current == null ||
                    !EventSystem.current.IsPointerOverGameObject());

                if (Keyboard.current.spaceKey.wasPressedThisFrame || clickedWorld)
                {
                    attackPressed = true;
                }
            }
        }

        // --- APPLY MOVEMENT ---
        rb.linearVelocity = new Vector2(
            moveInput * moveSpeed,
            rb.linearVelocity.y
        );

        // --- JUMP ---
        if (jumpPressed && isGrounded)
        {
            rb.linearVelocity = new Vector2(
                rb.linearVelocity.x,
                jumpForce
            );

            isGrounded = false;
        }

        // --- WAND ATTACK ---
        if (attackPressed &&
            wizard != null &&
            shooter != null &&
            Camera.main != null)
        {
            PlayerCrosshair crosshair = GetComponent<PlayerCrosshair>();

            if (crosshair != null)
            {
                shooter.FireAt(crosshair.GetAimWorldPosition());
            }
            else
            {
                float facing = !wizard.FacingRight ? -1f : 1f;

                shooter.FireAt(
                    (Vector2)transform.position +
                    new Vector2(facing * 10f, 1.5f)
                );
            }
        }

        // --- FALL DEATH CHECK ---
        if (transform.position.y <= -8 &&
            health != null &&
            !health.IsDead)
        {
            health.DieFromFalling();
        }
    }

    // Checks whether every active player has died.
    private static void CheckAllPlayersDead()
    {
        if (isLoadingGameOver || activePlayers.Count == 0)
            return;

        bool foundAlivePlayer = false;

        foreach (var player in activePlayers)
        {
            if (player == null)
                continue;

            PlayerHealth playerHealth =
                player.GetComponent<PlayerHealth>();

            // A player without a PlayerHealth component is treated as alive.
            if (playerHealth == null || !playerHealth.IsDead)
            {
                foundAlivePlayer = true;
                break;
            }
        }

        // Only load the GameMenu when no active player is alive.
        if (!foundAlivePlayer)
        {
            isLoadingGameOver = true;

            if (ScoreManager.Instance != null)
            {
                ScoreManager.Instance.SaveHighScore();
                ScoreManager.Instance.ReportCompletedRun();
            }

            SceneManager.LoadScene("GameMenu");
        }
    }

    // Detects when the player lands on a surface.
    void OnCollisionEnter2D(Collision2D collision)
    {
        foreach (ContactPoint2D contact in collision.contacts)
        {
            if (contact.normal.y > 0.5f)
            {
                isGrounded = true;
                break;
            }
        }
    }
}
