using UnityEngine;

public enum NightPhase
{
    Bar,
    Run,
    Home,
    Score
}

public class NightManager : MonoBehaviour
{
    public static NightManager Instance { get; private set; }

    [SerializeField] private GameObject barPhaseUI;
    [SerializeField] private GameObject runPhaseUI;
    [SerializeField] private GameObject homePhaseUI;
    [SerializeField] private GameObject scorePhaseUI;

    [SerializeField] private PlayerController playerController;
    [SerializeField] private Transform playerSpawnPoint;

    public NightPhase CurrentPhase { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        TransitionToPhase(NightPhase.Bar);
    }

    public void TransitionToPhase(NightPhase phase)
    {
        barPhaseUI.SetActive(false);
        runPhaseUI.SetActive(false);
        homePhaseUI.SetActive(false);
        scorePhaseUI.SetActive(false);

        CurrentPhase = phase;

        switch (phase)
        {
            case NightPhase.Bar:
                barPhaseUI.SetActive(true);
                OnEnterBar();
                break;
            case NightPhase.Run:
                runPhaseUI.SetActive(true);
                OnEnterRun();
                break;
            case NightPhase.Home:
                homePhaseUI.SetActive(true);
                OnEnterHome();
                break;
            case NightPhase.Score:
                scorePhaseUI.SetActive(true);
                OnEnterScore();
                break;
        }

        Debug.Log($"NightManager: Transitioned to {phase} phase");
    }

    private void OnEnterBar()
    {
        // Enable cursor, show bar selection UI, wait for player to confirm loadout
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        playerController.enabled = false;
    }

    private void OnEnterRun()
    {
        // Disable cursor, enable PlayerController, begin intoxication decay timer
        playerController.transform.position = playerSpawnPoint.position;
        playerController.transform.rotation = playerSpawnPoint.rotation;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        playerController.enabled = true;
    }

    private void OnEnterHome()
    {
        // Disable PlayerController, show home routines UI, trigger RhythmSystem
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        playerController.enabled = false;
    }

    private void OnEnterScore()
    {
        // Tally run score and home score, display results, show carry-forwards
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        playerController.enabled = false;
    }

    public void StartRun()
    {
        TransitionToPhase(NightPhase.Run);
    }

    public void CompleteRun()
    {
        TransitionToPhase(NightPhase.Home);
    }

    public void CompleteHome()
    {
        TransitionToPhase(NightPhase.Score);
    }

    public void StartNextNight()
    {
        // Will eventually notify CrawlManager
        TransitionToPhase(NightPhase.Bar);
    }
}
