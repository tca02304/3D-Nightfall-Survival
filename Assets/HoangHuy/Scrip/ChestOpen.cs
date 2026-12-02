using System.Collections;
using Nightfall.Stats;
using UnityEngine;

public enum ItemRarity { Common, Rare, Epic }

[System.Serializable]
public class RewardItem
{
    public string itemName;
    public GameObject itemPrefab;
    public ItemRarity rarity;
    [Range(0f, 100f)] public float dropRate = 50f;
}

[DisallowMultipleComponent]
public class ChestOpen : MonoBehaviour
{
    [Header("Legacy fields - preserved for existing chest prefabs")]
    public float interactDistance = 3f;
    public bool isOpen;
    public Transform lidTransform;
    public RewardItem[] possibleRewards;

    [Header("Chest opening animation")]
    [SerializeField] private Animator anim;
    [SerializeField] private string openTrigger = "Use";
    [SerializeField] private bool useProceduralLidWhenNoAnimator = true;
    [SerializeField] private bool forceProceduralLid;
    [SerializeField] private Vector3 lidOpenEuler = new Vector3(-100f, 0f, 0f);
    [SerializeField, Min(0.05f)] private float lidAnimationSeconds = 0.55f;

    private ChestPowerupReward boundReward;
    private Coroutine lidRoutine;

    // Locate the original chest animator without changing serialized legacy references.
    private void Awake()
    {
        if (anim == null) anim = GetComponentInChildren<Animator>(true);
        if (anim == null) anim = GetComponent<Animator>();
    }

    // Connect a preconfigured reward on a prefab that was placed directly in the scene.
    private void OnEnable()
    {
        if (boundReward == null) BindReward(GetComponentInParent<ChestPowerupReward>());
        if (boundReward == null) BindReward(GetComponentInChildren<ChestPowerupReward>(true));
    }

    // Connect rewards added by ChestManager at runtime.
    private void Start()
    {
        if (boundReward == null) BindReward(GetComponentInParent<ChestPowerupReward>());
        if (boundReward == null) BindReward(GetComponentInChildren<ChestPowerupReward>(true));
    }

    // Unsubscribe safely when an object is disabled or recycled.
    private void OnDisable()
    {
        BindReward(null);
        if (lidRoutine != null) { StopCoroutine(lidRoutine); lidRoutine = null; }
    }

    // Subscribe exactly once to the ManhInGame chest reward event.
    public void BindReward(ChestPowerupReward reward)
    {
        if (boundReward == reward) return;
        if (boundReward != null) boundReward.Opened -= OnRewardOpened;
        boundReward = reward;
        if (boundReward != null)
        {
            boundReward.Opened += OnRewardOpened;
            isOpen = boundReward.IsOpened;
        }
    }

    // Animate the chest once, only after gold and reward validation succeed.
    private void OnRewardOpened(PowerupDefinitionSO definition)
    {
        if (isOpen) return;
        isOpen = true;

        bool triggered = false;
        if (!forceProceduralLid && anim != null && anim.runtimeAnimatorController != null)
        {
            foreach (AnimatorControllerParameter parameter in anim.parameters)
            {
                if (parameter.name == openTrigger && parameter.type == AnimatorControllerParameterType.Trigger)
                {
                    anim.SetTrigger(openTrigger);
                    triggered = true;
                    break;
                }
            }
        }

        if (!triggered && (forceProceduralLid || useProceduralLidWhenNoAnimator))
        {
            if (lidTransform != null) lidRoutine = StartCoroutine(AnimateLid());
            else Debug.LogWarning("[ChestOpen] Missing Lid Transform; assign it or configure an Animator trigger 'Use'.", this);
        }
        else if (!triggered)
            Debug.LogWarning("[ChestOpen] Animator controller or trigger 'Use' is missing.", this);
    }

    // Rotate the lid around its prefab hinge without moving the chest body.
    private IEnumerator AnimateLid()
    {
        Quaternion original = lidTransform.localRotation;
        Quaternion target = original * Quaternion.Euler(lidOpenEuler);
        float time = 0f;
        while (time < lidAnimationSeconds)
        {
            time += Time.deltaTime;
            float t = Mathf.Clamp01(time / lidAnimationSeconds);
            t = t * t * (3f - 2f * t);
            lidTransform.localRotation = Quaternion.Slerp(original, target, t);
            yield return null;
        }
        lidTransform.localRotation = target;
        lidRoutine = null;
    }
}
