using UnityEngine;

public class PlayerVoiceAudio : MonoBehaviour
{
    [Header("Voice Sources")]
    [SerializeField] private AudioSource hupSource;
    [SerializeField] private AudioSource wooSource;
    [SerializeField] private AudioSource weeeeSource;
    [SerializeField] private AudioSource hitSource;

    [Header("Jump Voice Selection")]
    [SerializeField, Min(0.01f)] private float horizontalSpeedForFullScore = 10f;
    [SerializeField, Range(0f, 1f)] private float horizontalSpeedWeight = 0.75f;
    [SerializeField, Range(0f, 1f)] private float mediumJumpThreshold = 0.35f;
    [SerializeField, Range(0f, 1f)] private float longerJumpThreshold = 0.8f;

    private void Awake()
    {
        if (hupSource == null || wooSource == null || weeeeSource == null || hitSource == null)
            Debug.LogError("PlayerVoiceAudio requires HUP, WOO, WEEE, and AH AudioSources.", this);
    }

    private void OnValidate()
    {
        horizontalSpeedForFullScore = Mathf.Max(0.01f, horizontalSpeedForFullScore);
        mediumJumpThreshold = Mathf.Clamp01(mediumJumpThreshold);
        longerJumpThreshold = Mathf.Clamp(longerJumpThreshold, mediumJumpThreshold, 1f);
    }

    public void PlayJump(Vector3 horizontalVelocity, Vector2 moveInput)
    {
        float speedScore = Mathf.Clamp01(horizontalVelocity.magnitude / horizontalSpeedForFullScore);
        float inputScore = Mathf.Clamp01(moveInput.magnitude);
        float effortScore = speedScore * horizontalSpeedWeight
            + inputScore * (1f - horizontalSpeedWeight);

        AudioSource source = effortScore >= longerJumpThreshold
            ? weeeeSource
            : effortScore >= mediumJumpThreshold
                ? wooSource
                : hupSource;

        Play(source);
    }

    public void PlayHit()
    {
        Play(hitSource);
    }

    private void Play(AudioSource source)
    {
        if (source == null)
        {
            Debug.LogError("PlayerVoiceAudio cannot play because its AudioSource is not assigned.", this);
            return;
        }

        source.Play();
    }
}
