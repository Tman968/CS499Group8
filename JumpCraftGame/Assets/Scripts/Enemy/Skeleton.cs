using UnityEngine;

/// <summary>
/// A skeleton that marches toward the player without stepping off its platform, and hurls bones
/// that lead the player's movement. The wands wound it: fire sets it alight, ice chills and then
/// freezes it solid, lightning stuns it, and wind can blow it clean off a ledge. It can't aim
/// through steam or a blizzard. When its health runs out it collapses and drops its items: the
/// elemental crafting materials (ElementalItems) that make the fire, ice, wind and electric staffs.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class Skeleton : MonoBehaviour
{
    // Where the bone leaves the throwing hand, in frame pixels from the top-left. Matches
    // THROW_RELEASE_HAND in Tools/generate_combat_sprites.py.
    static readonly Vector2 ThrowReleasePixel = new(32.4f, 21.9f);

    /// <summary>One kind of item a skeleton can drop, rolled on its own when it dies.</summary>
    [System.Serializable]
    public class ItemDrop
    {
        public GameObject prefab;
        [Range(0f, 100f)]
        public float chance = 100f;
        public int minAmount = 1;
        public int maxAmount = 1;
    }

    [Header("Item Drops")]
    [Tooltip("Each entry is rolled separately when the skeleton dies. For now every skeleton drops all eight " +
             "elemental crafting materials (Ember Core, Ashen Branch, Glacial Shard, Frozen Heart, Gale Feather, " +
             "Stormwood, Stormglass, Lightning Rod).")]
    public ItemDrop[] drops = new ItemDrop[0];

    [Header("Spawn Settings")]
    [Tooltip("Offset from the skeleton's center where items will spawn.")]
    public Vector3 spawnOffset = new Vector3(0f, -0.5f, 0f);
    [Tooltip("Slight random spread so items don't spawn in the exact same pixel.")]
    public float dropSpread = 0.3f;

    [Header("Health")]
    [Tooltip("Elemental damage is measured against this: a one-second burst of fire or a few ice shards.")]
    public int maxHealth = 6;
    [Tooltip("Falling below this height (blown off a ledge, say) kills the skeleton.")]
    public float fallDeathY = -14f;
    [Tooltip("How far a hit knocks the skeleton back, in world units (about a quarter of a platform).")]
    public float knockbackDistance = 1f;
    [Tooltip("How long the knockback slide lasts, in seconds.")]
    public float knockbackTime = 0.16f;

    [Header("Movement")]
    public float walkSpeed = 1.6f;
    [Tooltip("How close (horizontally) the player must be before the skeleton notices them.")]
    public float noticeRange = 14f;
    [Tooltip("The skeleton stops advancing once this close to the player.")]
    public float keepDistance = 3f;
    [Tooltip("How far past its feet the skeleton checks for ground before stepping.")]
    public float ledgeLookAhead = 0.15f;
    [Tooltip("Heavy enough that the player can't shove the skeleton by walking into it.")]
    public float mass = 60f;

    [Header("Bone Throw")]
    public Sprite boneSprite;
    public Texture2D boneChips;
    [Tooltip("Damage per bone. The player has 100 health, so 34 kills in three hits.")]
    public float boneDamage = 34f;
    public float throwRange = 11f;
    public float throwCooldown = 2.4f;
    [Tooltip("Bone speed used to pick the flight time; the arc is then solved to hit exactly.")]
    public float boneSpeed = 11f;
    public float boneGravityScale = 1f;

    public bool IsDead { get; private set; }

    private Rigidbody2D rb;
    private Collider2D bodyCollider;
    private SkeletonAnimator animator;
    private Transform player;
    private Rigidbody2D playerBody;
    private Collider2D playerCollider;
    private Sprite[] chips;
    private float health;
    private float flinchTimer;
    private ElementStatus status;
    private float throwTimer;
    private float knockbackTimer;
    private float knockbackSpeed;
    private bool noticed;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        animator = GetComponent<SkeletonAnimator>();
        rb.mass = mass;
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        health = maxHealth;
        status = GetComponent<ElementStatus>();
        if (status == null)
        {
            status = gameObject.AddComponent<ElementStatus>();
            status.airResponse = 0.55f;
        }
        chips = SpriteStrip.SliceCentered(boneChips);
        // Don't open fire the instant the player appears.
        throwTimer = throwCooldown * 0.6f;
    }

    void Start()
    {
        UpdateTarget();
    }

    void UpdateTarget()
    {
        GameObject p1 = GameObject.FindWithTag("Player1");
        GameObject p2 = GameObject.FindWithTag("Player2");
        GameObject fallback = GameObject.FindWithTag("Player");

        // Ignore players who have died.
        if (p1 != null && p1.GetComponent<PlayerHealth>() != null &&
            p1.GetComponent<PlayerHealth>().IsDead)
        {
            p1 = null;
        }

        if (p2 != null && p2.GetComponent<PlayerHealth>() != null &&
            p2.GetComponent<PlayerHealth>().IsDead)
        {
            p2 = null;
        }

        if (fallback != null && fallback.GetComponent<PlayerHealth>() != null &&
            fallback.GetComponent<PlayerHealth>().IsDead)
        {
            fallback = null;
        }

        GameObject targetPlayer = null;

        if (p1 != null && p2 != null)
        {
            float dist1 = Vector3.Distance(transform.position, p1.transform.position);
            float dist2 = Vector3.Distance(transform.position, p2.transform.position);

            targetPlayer = dist1 < dist2 ? p1 : p2;
        }
        else
        {
            targetPlayer = p1 != null ? p1 : (p2 != null ? p2 : fallback);
        }

        if (targetPlayer != null)
        {
            player = targetPlayer.transform;
            playerBody = targetPlayer.GetComponent<Rigidbody2D>();
            playerCollider = targetPlayer.GetComponent<Collider2D>();
        }
        else
        {
            player = null;
            playerBody = null;
            playerCollider = null;
        }
    }

    void FixedUpdate()
    {
        var vy = rb.linearVelocity.y;
        if (IsDead) return;
        vy += status.ConsumeLift();
        // Wind and blasts carry the skeleton along on top of its own walking, even over the edge.
        // Solid ground soon stops a shove; frost and ice don't.
        if (Grounded() && !SurfaceGrid.Probe(new Vector2(bodyCollider.bounds.center.x, bodyCollider.bounds.min.y)).slippery)
            status.DampDrift(4f, Time.fixedDeltaTime);
        var drift = status.Drift;

        if (transform.position.y < fallDeathY)
        {
            Die();
            return;
        }

        // Frozen solid or stunned: no marching, only drifting.
        if (status.IsStunned)
        {
            rb.linearVelocity = new Vector2(drift, vy);
            return;
        }

        // Knocked back: slide away from the hit, but never off the edge of the platform.
        if (knockbackTimer > 0f)
        {
            knockbackTimer -= Time.fixedDeltaTime;
            var dir = Mathf.Sign(knockbackSpeed);
            rb.linearVelocity = new Vector2((CanStep(dir) ? knockbackSpeed : 0f) + drift, vy);
            return;
        }

        // Always set our own horizontal speed, so a player walking into us can't push us along.
        var vx = 0f;
        if (player != null && !animator.IsBusy && InNoticeRange())
        {
            var dx = player.position.x - transform.position.x;
            var dir = Mathf.Sign(dx);
            animator.Face(dir > 0f);
            if (Mathf.Abs(dx) > keepDistance && CanStep(dir)) vx = dir * walkSpeed * status.MoveMultiplier;
        }
        rb.linearVelocity = new Vector2(vx + drift, vy);
    }

    void Update()
    {
        if (IsDead) return;
        UpdateTarget();
        if (player == null) return;
        flinchTimer -= Time.deltaTime;

        // Spotting the wizard: a chatter of the jaw. While he's close, the war drums play.
        var near = InNoticeRange();
        if (near && !noticed) Sfx.Play("skel_alert", bodyCollider.bounds.center);
        noticed = near;
        if (near)
        {
            var dx = Mathf.Abs(player.position.x - transform.position.x);
            MusicDirector.ReportCombat(dx <= throwRange ? 1f : 0.6f);
        }
        if (status.IsStunned) return;
        throwTimer -= Time.deltaTime;
        if (throwTimer > 0f || animator.IsBusy || !Grounded()) return;

        // Steam and blizzards hide the player.
        if (ElementWorld.SightBlocked(bodyCollider.bounds.center, PlayerCenter())) return;

        var toPlayer = PlayerCenter() - (Vector2)transform.position;
        if (Mathf.Abs(toPlayer.x) <= throwRange && Mathf.Abs(toPlayer.y) <= throwRange * 0.7f)
        {
            animator.Face(toPlayer.x > 0f);
            animator.PlayThrow(ThrowBone);
            throwTimer = throwCooldown * Random.Range(0.85f, 1.15f);
        }
    }

    bool InNoticeRange()
    {
        var d = player.position - transform.position;
        return Mathf.Abs(d.x) <= noticeRange && Mathf.Abs(d.y) <= noticeRange * 0.6f;
    }

    // True if there is ground to stand on just past our feet in this direction, and no wall.
    bool CanStep(float dir)
    {
        var bounds = bodyCollider.bounds;
        var ahead = new Vector2(dir > 0f ? bounds.max.x + ledgeLookAhead : bounds.min.x - ledgeLookAhead,
                                bounds.min.y + 0.1f);
        if (!HitsGround(Physics2D.RaycastAll(ahead, Vector2.down, 0.5f))) return false;
        var chest = new Vector2(bounds.center.x, bounds.center.y);
        return !HitsGround(Physics2D.RaycastAll(chest, new Vector2(dir, 0f), bounds.extents.x + ledgeLookAhead));
    }

    bool Grounded()
    {
        var bounds = bodyCollider.bounds;
        return HitsGround(Physics2D.RaycastAll(new Vector2(bounds.center.x, bounds.min.y + 0.05f), Vector2.down, 0.2f));
    }

    // Ground is any solid collider that isn't a moving body (platforms have no Rigidbody2D).
    bool HitsGround(RaycastHit2D[] hits)
    {
        foreach (var hit in hits)
        {
            if (hit.collider.isTrigger || hit.collider == bodyCollider) continue;
            var body = hit.collider.attachedRigidbody;
            if (body == null || body.bodyType == RigidbodyType2D.Static) return true;
        }
        return false;
    }

    Vector2 PlayerCenter() => playerCollider != null ? (Vector2)playerCollider.bounds.center : (Vector2)player.position;

    void ThrowBone()
    {
        if (IsDead || player == null) return;
        var from = (Vector2)animator.ReleasePoint(ThrowReleasePixel);
        var target = PlayerCenter();
        var flightTime = Mathf.Clamp(Vector2.Distance(from, target) / boneSpeed, 0.35f, 1.1f);

        // Lead the target: aim where the player will be when the bone gets there.
        if (playerBody != null)
        {
            var v = playerBody.linearVelocity;
            target.x += v.x * flightTime;
            if (Mathf.Abs(v.y) > 0.1f)
            {
                var g = Physics2D.gravity.y * playerBody.gravityScale;
                var fall = v.y * flightTime + 0.5f * g * flightTime * flightTime;
                // Don't chase a jump below where the player could land.
                target.y += Mathf.Max(fall, -3f);
            }
        }

        var velocity = BoneProjectile.LaunchVelocity(from, target, flightTime, boneGravityScale);
        BoneProjectile.Throw(boneSprite, chips, from, velocity, boneDamage, boneGravityScale, rb);
        Sfx.Play("skel_throw", from);
    }

    /// <summary>
    /// Wounds the skeleton with an element's continuous damage. It flinches (and sheds chips) at
    /// most a few times a second, however many motes hit it, and only if flinch is set.
    /// </summary>
    public void TakeElementalDamage(float damage, Vector2 direction, bool flinch)
    {
        if (IsDead || damage <= 0f) return;
        health -= damage;
        if (health <= 0f)
        {
            SpawnChips(Mathf.Abs(direction.x) > 0.01f ? Mathf.Sign(direction.x) : 1f, 10);
            Die();
            return;
        }
        if (!flinch || flinchTimer > 0f || status.IsFrozen) return;
        flinchTimer = 0.35f;
        var dir = Mathf.Abs(direction.x) > 0.01f ? Mathf.Sign(direction.x)
            : player != null ? Mathf.Sign(transform.position.x - player.position.x) : 1f;
        SpawnChips(dir, 3);
        Sfx.Play("skel_hurt", bodyCollider.bounds.center, 0.8f);
        animator.Face(dir < 0f);
        animator.PlayHurt();
        knockbackSpeed = dir * knockbackDistance * 0.4f / knockbackTime;
        knockbackTimer = knockbackTime;
        throwTimer = Mathf.Max(throwTimer, 0.4f);
    }

    /// <summary>Wounds the skeleton. hitVelocity is the projectile's velocity, used for knockback.</summary>
    public void TakeHit(int damage, Vector2 hitVelocity)
    {
        if (IsDead) return;
        health -= damage;
        var dir = Mathf.Abs(hitVelocity.x) > 0.01f ? Mathf.Sign(hitVelocity.x)
            : player != null ? Mathf.Sign(transform.position.x - player.position.x) : 1f;
        SpawnChips(dir, health <= 0 ? 10 : 5);

        if (health <= 0)
        {
            Die();
            return;
        }

        // Turn to face the attacker and stagger back.
        Sfx.Play("skel_hurt", bodyCollider.bounds.center);
        animator.Face(dir < 0f);
        animator.PlayHurt();
        knockbackSpeed = dir * knockbackDistance / knockbackTime;
        knockbackTimer = knockbackTime;
        throwTimer = Mathf.Max(throwTimer, 0.6f);
    }

    void SpawnChips(float dir, int count)
    {
        if (chips.Length == 0) return;
        var center = bodyCollider.bounds.center;
        for (var i = 0; i < count; i++)
        {
            var v = new Vector2(dir * Random.Range(1f, 4f), Random.Range(1.5f, 5f));
            SpriteFx.Spawn(new[] { chips[i % chips.Length] }, center + (Vector3)(Random.insideUnitCircle * 0.3f),
                           1f, Random.Range(0.45f, 0.8f), 12, Color.white)
                .Moving(v, 18f, Random.Range(-600f, 600f)).FadingFrom(0.65f);
        }
    }

    void Die()
    {
        if (IsDead) return;
        IsDead = true;
        Sfx.Play("skel_death", bodyCollider.bounds.center);
        if (animator != null) animator.enabled = true;
        if (animator != null && animator.body != null) animator.body.color = Color.white;
        knockbackTimer = 0f;
        // Freeze the heap of bones in place, and let the player and the dropped items pass through it.
        rb.linearVelocity = Vector2.zero;
        rb.bodyType = RigidbodyType2D.Kinematic;
        bodyCollider.enabled = false;
        animator.PlayDeath(() =>
        {
            DropItems();
            Destroy(gameObject, 1.5f);
        });
    }

    void DropItems()
    {
        Vector3 baseSpawnPos = transform.position + spawnOffset;

        // Roll each kind of drop, then burst them out of the heap of bones in a fan, so a handful
        // of materials lands spread across the platform instead of in one pile.
        var toDrop = new System.Collections.Generic.List<GameObject>();
        if (drops != null)
        {
            foreach (var drop in drops)
            {
                if (drop == null || drop.prefab == null || Random.value > drop.chance / 100f) continue;
                int count = Random.Range(drop.minAmount, Mathf.Max(drop.minAmount, drop.maxAmount) + 1);
                for (int i = 0; i < count; i++) toDrop.Add(drop.prefab);
            }
        }
        if (toDrop.Count == 0) return;

        // Aim the fan to land on the platform the skeleton fell on, never over its edge.
        float minX = baseSpawnPos.x - 2.2f;
        float maxX = baseSpawnPos.x + 2.2f;
        float groundY = transform.position.y;
        if (FindPlatformBelow(out Bounds platform, out float top))
        {
            minX = Mathf.Max(minX, platform.min.x + 0.4f);
            maxX = Mathf.Min(maxX, platform.max.x - 0.4f);
            if (minX > maxX) minX = maxX = Mathf.Clamp(baseSpawnPos.x, platform.min.x + 0.2f, platform.max.x - 0.2f);
            groundY = top;
        }

        Sfx.Play("loot_burst", baseSpawnPos);
        for (int i = 0; i < toDrop.Count; i++)
        {
            float t = toDrop.Count == 1 ? 0.5f : i / (float)(toDrop.Count - 1);
            Vector3 scatterPos = baseSpawnPos + new Vector3(Random.Range(-dropSpread, dropSpread), Random.Range(0f, dropSpread), 0f);
            GameObject dropped = Instantiate(toDrop[i], scatterPos, Quaternion.identity);

            // Ensure enemy drops are not flagged as player-dropped
            WorldItem wi = dropped.GetComponent<WorldItem>();
            if (wi != null) wi.droppedByPlayer = false;

            Rigidbody2D body = dropped.GetComponent<Rigidbody2D>();
            if (body == null || body.bodyType != RigidbodyType2D.Dynamic) continue;

            // Toss it up and across so it comes down at its spot in the fan.
            float g = Mathf.Max(0.1f, -Physics2D.gravity.y * body.gravityScale);
            float up = Random.Range(3.5f, 4.5f);
            float drop = Mathf.Max(0f, scatterPos.y - groundY);
            float airTime = (up + Mathf.Sqrt(up * up + 2f * g * drop)) / g;
            float landX = Mathf.Lerp(minX, maxX, t);
            body.linearVelocity = new Vector2((landX - scatterPos.x) / airTime, up);
        }
    }

    // The solid platform under the skeleton (platforms have no Rigidbody2D), and the height of its top.
    bool FindPlatformBelow(out Bounds bounds, out float top)
    {
        bounds = default;
        top = 0f;
        var best = float.MaxValue;
        foreach (var hit in Physics2D.RaycastAll((Vector2)transform.position + Vector2.up * 0.5f, Vector2.down, 6f))
        {
            if (hit.collider.isTrigger || hit.collider.attachedRigidbody != null || hit.normal.y < 0.5f) continue;
            if (hit.distance >= best) continue;
            best = hit.distance;
            bounds = hit.collider.bounds;
            top = hit.point.y;
        }
        return best < float.MaxValue;
    }
}
