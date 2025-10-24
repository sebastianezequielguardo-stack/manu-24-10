using UnityEngine;

public class InputManager : MonoBehaviour
{
    [Header("Input Configuration")]
    public KeyCode[] laneKeys = { KeyCode.D, KeyCode.F, KeyCode.J, KeyCode.K, KeyCode.L }; // Fortnite-style key layout
    public KeyCode pauseKey = KeyCode.Escape;
    public KeyCode restartKey = KeyCode.R;
    
    [Header("Controller Pause")]
    public KeyCode controllerPauseButton = KeyCode.Joystick1Button9; // Options button
    public KeyCode controllerRestartButton = KeyCode.Joystick1Button8; // Share button
    
    [Header("Controller Support")]
    public bool useController = true;
    public KeyCode[] controllerButtons = { 
        KeyCode.Joystick1Button4, // L1 (Verde)
        KeyCode.Joystick1Button2, // Square/Cuadrado (Rojo)
        KeyCode.Joystick1Button0, // X (Azul)
        KeyCode.Joystick1Button1, // Circle/Círculo (Amarillo)
        KeyCode.Joystick1Button5  // R1 (Rosa)
    };
    
    [Header("Input Feedback")]
    public GameObject[] hitEffects; // Visual effects for each lane
    public AudioSource hitSound;
    public AudioSource missSound;
    
    [Header("Chord Settings")]
    public ChordInputSettings chordSettings; // Scriptable object with chord configuration
    
    private GameplayManager gameplayManager;
    private bool[] keyHeld = new bool[5]; // Track held keys for sustained notes
    private bool[] keyPressedThisFrame = new bool[5]; // Track keys pressed this frame for chord detection
    private float[] keyPressTime = new float[5]; // Time when each key was pressed
    
    // Default settings if no ScriptableObject is assigned
    private float chordDetectionWindow = 0.05f;
    private float chordTimeTolerance = 0.1f;
    private bool enableChordDebugLogging = true;

    void Start()
    {
        gameplayManager = GameplayManager.Instance;
        
        // Initialize key arrays
        keyHeld = new bool[laneKeys.Length];
        keyPressedThisFrame = new bool[laneKeys.Length];
        keyPressTime = new float[laneKeys.Length];
        
        // Load chord settings
        LoadChordSettings();
        
        // Subscribe to events for feedback
        if (gameplayManager != null)
        {
            gameplayManager.OnNoteHit += OnNoteHitFeedback;
            gameplayManager.OnNoteMissed += OnNoteMissedFeedback;
        }
    }

    void Update()
    {
        if (gameplayManager == null || !gameplayManager.isGameActive)
            return;
            
        HandleGameplayInput();
        HandleSystemInput();
    }
    
    void HandleGameplayInput()
    {
        // Reset frame-specific tracking
        for (int i = 0; i < keyPressedThisFrame.Length; i++)
        {
            keyPressedThisFrame[i] = false;
        }
        
        // Detect input from keyboard and controller
        for (int i = 0; i < laneKeys.Length; i++)
        {
            bool keyboardPressed = Input.GetKeyDown(laneKeys[i]);
            bool controllerPressed = useController && i < controllerButtons.Length && Input.GetKeyDown(controllerButtons[i]);
            bool keyboardHeld = Input.GetKey(laneKeys[i]);
            bool controllerHeld = useController && i < controllerButtons.Length && Input.GetKey(controllerButtons[i]);
            bool keyboardReleased = Input.GetKeyUp(laneKeys[i]);
            bool controllerReleased = useController && i < controllerButtons.Length && Input.GetKeyUp(controllerButtons[i]);
            
            // Input press detection (keyboard OR controller)
            if (keyboardPressed || controllerPressed)
            {
                keyHeld[i] = true;
                keyPressedThisFrame[i] = true;
                keyPressTime[i] = Time.time;
                TriggerLaneEffect(i, true);
                
                // Input detectado (sin log para reducir spam)
            }
            
            // Update held state (keyboard OR controller)
            keyHeld[i] = keyboardHeld || controllerHeld;
            
            // Input release detection
            if (keyboardReleased || controllerReleased)
            {
                if (!keyboardHeld && !controllerHeld) // Only release if both are released
                {
                    keyHeld[i] = false;
                    TriggerLaneEffect(i, false);
                }
            }
        }
        
        // Process chord detection after all keys are checked
        ProcessChordInput();
    }
    
    void HandleSystemInput()
    {
        // Pause/Resume (keyboard OR controller)
        bool pausePressed = Input.GetKeyDown(pauseKey) || (useController && Input.GetKeyDown(controllerPauseButton));
        
        if (pausePressed)
        {
            if (gameplayManager.isPaused)
            {
                gameplayManager.ResumeGame();
                Debug.Log("▶️ Juego reanudado");
            }
            else
            {
                gameplayManager.PauseGame();
                Debug.Log("⏸️ Juego pausado");
            }
        }
        
        // Restart (only when paused) - keyboard OR controller
        bool restartPressed = Input.GetKeyDown(restartKey) || (useController && Input.GetKeyDown(controllerRestartButton));
        
        if (gameplayManager.isPaused && restartPressed)
        {
            // Reiniciar cargando la escena actual
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            Debug.Log("🔄 Escena reiniciada");
        }
    }

    void ProcessChordInput()
    {
        // Find all keys pressed this frame or within the chord detection window
        var chordLanes = new System.Collections.Generic.List<int>();
        float currentTime = Time.time;
        
        for (int i = 0; i < laneKeys.Length; i++)
        {
            if (keyPressedThisFrame[i] || (keyHeld[i] && (currentTime - keyPressTime[i]) <= chordDetectionWindow))
            {
                chordLanes.Add(i);
            }
        }
        
        if (chordLanes.Count > 0)
        {
            // Try to hit chord or individual notes
            if (chordLanes.Count >= GetMinimumChordSize())
            {
                TryHitChord(chordLanes);
            }
            else if (chordLanes.Count == 1 && keyPressedThisFrame[chordLanes[0]])
            {
                // Single note hit this frame
                TryHitNote(chordLanes[0]);
            }
        }
    }
    
    void TryHitNote(int laneIndex)
    {
        if (gameplayManager.TryHitNote(laneIndex, out HitAccuracy accuracy))
        {
            // Note was hit successfully
            PlayHitSound(accuracy);
        }
        else
        {
            // No note to hit or missed
            PlayMissSound();
        }
    }
    
    void TryHitChord(System.Collections.Generic.List<int> chordLanes)
    {
        if (gameplayManager.TryHitChord(chordLanes, out HitAccuracy accuracy))
        {
            // Chord was hit successfully
            PlayHitSound(accuracy);
            if (enableChordDebugLogging)
                Debug.Log($"🎯 Chord hit successfully! Lanes: [{string.Join(", ", chordLanes)}]");
        }
        else
        {
            // Try individual notes as fallback
            bool anyHit = false;
            foreach (int lane in chordLanes)
            {
                if (keyPressedThisFrame[lane] && gameplayManager.TryHitNote(lane, out HitAccuracy noteAccuracy))
                {
                    PlayHitSound(noteAccuracy);
                    anyHit = true;
                }
            }
            
            if (!anyHit)
            {
                PlayMissSound();
                if (enableChordDebugLogging)
                    Debug.Log($"❌ Chord miss! Lanes: [{string.Join(", ", chordLanes)}]");
            }
        }
    }
    
    void TriggerLaneEffect(int laneIndex, bool pressed)
    {
        if (hitEffects != null && laneIndex < hitEffects.Length && hitEffects[laneIndex] != null)
        {
            // Activate/deactivate visual effect for the lane
            hitEffects[laneIndex].SetActive(pressed);
        }
        
        // Also trigger highway setup lane effect if available
        HighwaySetup highway = FindFirstObjectByType<HighwaySetup>();
        if (highway != null && pressed)
        {
            highway.TriggerLaneHitEffect(laneIndex);
        }
    }
    
    void PlayHitSound(HitAccuracy accuracy)
    {
        if (hitSound != null)
        {
            // Adjust pitch based on accuracy
            switch (accuracy)
            {
                case HitAccuracy.Perfect:
                    hitSound.pitch = 1.2f;
                    break;
                case HitAccuracy.Great:
                    hitSound.pitch = 1.1f;
                    break;
                case HitAccuracy.Good:
                    hitSound.pitch = 1.0f;
                    break;
            }
            
            hitSound.Play();
        }
    }
    
    void PlayMissSound()
    {
        if (missSound != null)
        {
            missSound.Play();
        }
    }
    
    void OnNoteHitFeedback(NoteData noteData, HitAccuracy accuracy)
    {
        // Additional feedback when a note is hit
        // Hit feedback
    }
    
    void OnNoteMissedFeedback(NoteData noteData)
    {
        // Additional feedback when a note is missed
        // Miss feedback
    }
    
    void RestartSong()
    {
        // Restart the current song
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }
    
    // Public method to check if a key is currently held (for sustained notes)
    public bool IsKeyHeld(int laneIndex)
    {
        return laneIndex >= 0 && laneIndex < keyHeld.Length && keyHeld[laneIndex];
    }
    
    void LoadChordSettings()
    {
        if (chordSettings != null)
        {
            chordDetectionWindow = chordSettings.chordDetectionWindow;
            chordTimeTolerance = chordSettings.chordTimeTolerance;
            enableChordDebugLogging = chordSettings.enableChordDebugLogging;
        }
    }
    
    int GetMinimumChordSize()
    {
        return chordSettings != null ? chordSettings.minimumChordSize : 2;
    }
    
    void PlayChordHitSound(HitAccuracy accuracy)
    {
        if (hitSound != null)
        {
            float basePitch = chordSettings != null ? chordSettings.chordHitSoundPitch : 1.3f;
            
            switch (accuracy)
            {
                case HitAccuracy.Perfect:
                    hitSound.pitch = basePitch * 1.1f;
                    break;
                case HitAccuracy.Great:
                    hitSound.pitch = basePitch;
                    break;
                case HitAccuracy.Good:
                    hitSound.pitch = basePitch * 0.9f;
                    break;
            }
            
            hitSound.Play();
        }
    }
    
    // Método público para verificar si una tecla fue presionada este frame
    public bool WasKeyPressedThisFrame(int laneIndex)
    {
        if (laneIndex < 0 || laneIndex >= keyPressedThisFrame.Length) return false;
        return keyPressedThisFrame[laneIndex];
    }
    
    void OnDestroy()
    {
        // Unsubscribe from events
        if (gameplayManager != null)
        {
            gameplayManager.OnNoteHit -= OnNoteHitFeedback;
            gameplayManager.OnNoteMissed -= OnNoteMissedFeedback;
        }
    }
}
