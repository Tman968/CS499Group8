using UnityEngine;
using UnityEngine.UI;

public class PlayerHealth : MonoBehaviour
{
    [Header("Health Settings")]
    public float maxHealth = 100f;
    private float currentHealth;

    [Header("UI Reference")]
    public Slider healthBarSlider;

    [Header("Hit Settings")]
    [Tooltip("Seconds after a hit during which further hits do nothing")]
    public float invulnerableSeconds = 0.6f;


    private float invulnerableTimer;
    private bool isDead;
    private WizardAnimator wizard;

    public bool IsDead => isDead;

    void Start()
    {
        currentHealth = maxHealth;
        wizard = GetComponent<WizardAnimator>();

        if (healthBarSlider != null)
        {
            healthBarSlider.maxValue = maxHealth;
            healthBarSlider.value = currentHealth;
        }
    }

    void Update()
    {
        invulnerableTimer -= Time.deltaTime;

        // Low on health: a heartbeat, louder the closer to death.
        var fraction = currentHealth / maxHealth;
        if (!isDead && fraction < 0.35f)
            Sfx.Loop(this, "heartbeat", transform.position, Mathf.Lerp(1f, 0.35f, fraction / 0.35f));
    }

    public void TakeDamage(float damageAmount)
    {
        if (isDead || invulnerableTimer > 0f) return;
        invulnerableTimer = invulnerableSeconds;

        currentHealth -= damageAmount;
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);

        if (healthBarSlider != null)
        {
            healthBarSlider.value = currentHealth;
        }

        if (wizard != null)
        {
            wizard.Flash();
        }

        // Scrapes (a burn's tick, a thorn) are softer than a real blow.
        if (currentHealth > 0)
            Sfx.Play("hurt", transform.position, Mathf.Lerp(0.35f, 1f, damageAmount / 25f));

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    public void DieFromFalling()
    {
        if (!isDead)
        {
            Die();
        }
    }

    void Die()
    {
        isDead = true;
        Debug.Log(gameObject.name + " has died!");
        Sfx.Play("death", transform.position);

        // In co-op the music only falls away once nobody is left standing.
        if (AllPlayersDead())
        {
            Sfx.PlayFlat("sting_death");
            MusicDirector.PlayerDied();
        }

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
        {
            renderer.enabled = false;
        }

        foreach (Collider2D playerCollider in GetComponents<Collider2D>())
        {
            playerCollider.enabled = false;
        }
    }

    static bool AllPlayersDead()
    {
        foreach (var other in FindObjectsByType<PlayerHealth>(FindObjectsInactive.Exclude))
            if (!other.IsDead) return false;
        return true;
    }
}
