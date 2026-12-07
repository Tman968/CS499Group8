using System.Collections.Generic;
using UnityEngine;

public class PlatformGenerator : MonoBehaviour
{
    public Transform player;
    public Transform player2;
    public Transform startingPlatform;
    public GameObject platformPrefab;
    public GameObject portalPrefab;
    public GameObject craftingPlatformPrefab;
    public Camera mainCamera;

    public float gapBetweenPlatforms = 4f;
    public float platformY = 0f;
    public float spawnAheadDistance = 28f;
    private float platformZ = 0f;

    //Multi-Level Generation
    public int currentLevel = 1;
    public float portalMultiplier = 1.25f;
    public int baseMinPortalPlatforms = 4;
    public int baseMaxPortalPlatforms = 7;
    private int minPortalPlatforms;
    private int maxPortalPlatforms;
    public LevelManager levelManager;
    private int portalSpawnIndex;
    private int craftingPlatformSpawnIndex;
    private int guaranteedSkeletonPlatformIndex;
    private int platformCount = 0;
    private bool portalSpawned = false;

    private Vector3 levelStartPosition;

    //Random Y-Values
    public float minY = -5f;
    public float maxY = 0f;
    public float maxJumpHeight = 2.5f; //Max difference in +y that a platform can spawn from the previous
    private float previousPlatformY = -4f;


    public float cleanupBehindDistance = 15f;

    //Optional: furnishes new platforms with puddles, crates, hazards and skeletons for the wands to work on.
    public LevelDressing dressing;
    private GameObject lastPlatform;

    private List<GameObject> spawnedPlatforms =
        new List<GameObject>();

    private float nextSpawnX;
    private float platformWidth;

    void Start()
    {
        platformZ = startingPlatform.position.z;
        levelStartPosition = startingPlatform.position;
        // Get the width of the regular platform
        SpriteRenderer platformRenderer =
            platformPrefab.GetComponentInChildren<SpriteRenderer>();

        platformWidth = platformRenderer.bounds.size.x;

        // Find the right edge of the starting platform
        SpriteRenderer startRenderer =
            startingPlatform.GetComponentInChildren<SpriteRenderer>();

        float startRightEdge = startRenderer.bounds.max.x;

        platformZ = startingPlatform.position.z;

        // Set the first platform's spawn position
        nextSpawnX = startRightEdge + gapBetweenPlatforms + platformWidth / 2f;
        lastPlatform = startingPlatform.gameObject;
        if (dressing == null) dressing = GetComponent<LevelDressing>();

        //Generate the random platform count for the level (when the portal will spawn)
        CalculatePortalRange();
        portalSpawnIndex = Random.Range(minPortalPlatforms, maxPortalPlatforms + 1);
        craftingPlatformSpawnIndex = Random.Range(2, portalSpawnIndex);
        ChooseGuaranteedSkeletonPlatform();
        if (dressing != null)
            dressing.SetGuaranteedSkeletonPlatform(guaranteedSkeletonPlatformIndex);
        Debug.Log("Level " + currentLevel +
          " portal will spawn at platform " + portalSpawnIndex);

        GeneratePlatforms();
    }

    void Update()
    {
        GeneratePlatforms();
        //CleanupPlatforms();
    }

    void GeneratePlatforms()
    {
        PlayerHealth health1 = player != null
            ? player.GetComponent<PlayerHealth>()
            : null;

        PlayerHealth health2 = player2 != null
            ? player2.GetComponent<PlayerHealth>()
            : null;

        bool player1Alive = player != null &&
                            (health1 == null || !health1.IsDead);

        bool player2Alive = player2 != null &&
                            (health2 == null || !health2.IsDead);

        Transform activePlayer = null;

        if (player1Alive && player2Alive)
        {
            activePlayer = player.position.x >= player2.position.x
                ? player
                : player2;
        }
        else if (player1Alive)
        {
            activePlayer = player;
        }
        else if (player2Alive)
        {
            activePlayer = player2;
        }

        if (activePlayer == null) return;

        float spawnLimit = activePlayer.position.x + spawnAheadDistance;
        float randomHeight = 0f;
        float highestY = 0f;

        while (nextSpawnX < spawnLimit && !portalSpawned)
        {
            highestY = Mathf.Min(maxY, previousPlatformY + maxJumpHeight);
            randomHeight = Random.Range(minY, highestY);

            Vector3 spawnPosition = new Vector3(nextSpawnX, randomHeight, platformZ);

            GameObject prefabToSpawn;

            platformCount++;

            if (platformCount == portalSpawnIndex)
            {
                prefabToSpawn = portalPrefab;
                portalSpawned = true;

                Debug.Log("Spawning portal at platform " + platformCount);
            }
            else if (platformCount == craftingPlatformSpawnIndex)
            {
                prefabToSpawn = craftingPlatformPrefab;

                Debug.Log("Spawning crafting platform at platform " + platformCount);
            }
            else
            {
                prefabToSpawn = platformPrefab;
            }

            GameObject newPlatform = Instantiate(
                prefabToSpawn,
                spawnPosition,
                Quaternion.identity
            );

            if (prefabToSpawn == portalPrefab)
            {
                PortalTrigger portalTrigger =
                    newPlatform.GetComponentInChildren<PortalTrigger>();

                portalTrigger.levelManager = levelManager;
            }

            spawnedPlatforms.Add(newPlatform);

            // Obstacles (puddles, lava, crates, brambles, pendulum axes, skeletons, rune lifts) go on
            // ordinary platforms only; the crafting island and the portal platform stay clear.
            if (dressing != null && prefabToSpawn == platformPrefab)
                dressing.Decorate(newPlatform, lastPlatform);
            lastPlatform = newPlatform;

            nextSpawnX += platformWidth + gapBetweenPlatforms;

            previousPlatformY = newPlatform.transform.position.y;
        }
    }

    void CleanupPlatforms()
    {

        //Deletion of Normal Platforms
        float cameraLeftEdge = mainCamera.ViewportToWorldPoint(new Vector3(0f, 0.5f, 0f)).x;

        float cleanupLimit = cameraLeftEdge - cleanupBehindDistance;

        for (int i = spawnedPlatforms.Count - 1; i >= 0; i--)
        {
            GameObject platform = spawnedPlatforms[i];

            SpriteRenderer renderer =
                platform.GetComponentInChildren<SpriteRenderer>();

            if (renderer.bounds.max.x < cleanupLimit)
            {
                Destroy(platform);
                spawnedPlatforms.RemoveAt(i);
            }
        }

        // Deletion of Starting Platform
        if (startingPlatform != null)
        {
            SpriteRenderer renderer =
                startingPlatform.GetComponentInChildren<SpriteRenderer>();

            if (renderer.bounds.max.x < cleanupLimit)
            {
                Debug.Log("STARTING PLATFORM DESTROYED BY CLEANUP!");
                Destroy(startingPlatform.gameObject);
                startingPlatform = null;
            }
        }
    }


    public Vector3 ResetForNewLevel(GameObject startingPlatformPrefab)
    {
        // Delete all remaining platforms from the previous level
        foreach (GameObject platform in spawnedPlatforms)
        {
            Destroy(platform);
        }

        spawnedPlatforms.Clear();

        // Delete the previous starting platform if it still exists (only a scene object: at level 1
        // startingPlatform may be the prefab asset itself, which can't be destroyed)
        if (startingPlatform != null && startingPlatform.gameObject.scene.IsValid())
        {
            Destroy(startingPlatform.gameObject);
        }

        // Create a new starting platform at the original level position
        GameObject newStartingPlatform = Instantiate(
            startingPlatformPrefab,
            levelStartPosition,
            Quaternion.identity
        );

        startingPlatform = newStartingPlatform.transform;
        lastPlatform = newStartingPlatform;
        if (dressing != null) dressing.ResetForNewLevel();

        Debug.Log("NEW STARTING PLATFORM CREATED AT: " + startingPlatform.position);

        // Reset platform generation variables
        platformCount = 0;
        portalSpawned = false;
        previousPlatformY = -4f;
        platformZ = startingPlatform.position.z;

        // Calculate the next platform spawn position
        SpriteRenderer startRenderer =
            startingPlatform.GetComponentInChildren<SpriteRenderer>();

        float startRightEdge = startRenderer.bounds.max.x;

        nextSpawnX = startRightEdge + gapBetweenPlatforms + platformWidth / 2f;

        CalculatePortalRange();

        // Select a new portal position
        portalSpawnIndex = Random.Range(
            minPortalPlatforms,
            maxPortalPlatforms + 1
        );
        // New level crafting Island generation
        craftingPlatformSpawnIndex = Random.Range(2, portalSpawnIndex);
        ChooseGuaranteedSkeletonPlatform();
        if (dressing != null)
            dressing.SetGuaranteedSkeletonPlatform(guaranteedSkeletonPlatformIndex);

        Debug.Log("Starting Level. Portal will spawn at platform " + portalSpawnIndex);

        // Return the player's new spawn position above the starting platform
        return new Vector3(
            startingPlatform.position.x,
            startRenderer.bounds.max.y + 2f,
            startingPlatform.position.z
        );
    }

    void ChooseGuaranteedSkeletonPlatform()
    {
        List<int> eligiblePlatforms = new List<int>();
        int regularPlatformsSeen = 0;

        for (int i = 1; i < portalSpawnIndex; i++)
        {
            // Crafting platforms cannot contain skeletons.
            if (i == craftingPlatformSpawnIndex)
                continue;

            regularPlatformsSeen++;

            // Preserve the bare-platform introduction.
            if (dressing != null && regularPlatformsSeen <= dressing.barePlatforms)
                continue;

            eligiblePlatforms.Add(regularPlatformsSeen);
        }

        if (eligiblePlatforms.Count == 0)
        {
            guaranteedSkeletonPlatformIndex = -1;
            Debug.LogWarning("No eligible platform found for guaranteed skeleton.");
            return;
        }

        guaranteedSkeletonPlatformIndex = eligiblePlatforms[
            Random.Range(0, eligiblePlatforms.Count)
        ];

        Debug.Log("Guaranteed skeleton selected for platform " +
                  guaranteedSkeletonPlatformIndex);
    }

    void CalculatePortalRange()
    {
        minPortalPlatforms = Mathf.RoundToInt(
            baseMinPortalPlatforms * Mathf.Pow(portalMultiplier, currentLevel - 1)
        );

        maxPortalPlatforms = Mathf.RoundToInt(
            baseMaxPortalPlatforms * Mathf.Pow(portalMultiplier, currentLevel - 1)
        );
    }
}
