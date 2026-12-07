using UnityEngine;

public class DayCycle : MonoBehaviour
{
    public bool alwaysDay;

    public static float dayDuration = 1f;

    public float nightDuration = 0.5f;

    public float timeSpeed = 0.01f;

    public static float time;

    public Transform sun;

    public Material sky;

    public float skyOffset;

    public MeshRenderer water;

    public Color waterColor;

    public Color waterShallowColor;

    public Material skybox;

    public Light sunLight;

    public Light moonLight;

    public Color dayFog;

    public Color nightFog;

    public Color waterFog;

    private float desiredSunlight;

    private float desiredMoonlight;

    public AnimationCurve waterGraph;

    public static float totalTime { get; private set; }

    private void Awake()
    {
        if (sky != null)
        {
            sky.mainTextureOffset = new Vector2(0.5f, 0f);
        }
        if (water != null && water.material != null)
        {
            Material mat = water.material;
            if (mat.HasProperty("_ShallowColor"))
            {
                waterColor = mat.GetColor("_ShallowColor");
            }
            else if (mat.HasProperty("_BaseColor"))
            {
                waterColor = mat.GetColor("_BaseColor");
            }
            else if (mat.HasProperty("_Color"))
            {
                waterColor = mat.GetColor("_Color");
            }

            if (mat.HasProperty("_DeepColor"))
            {
                waterShallowColor = mat.GetColor("_DeepColor");
            }
            else
            {
                waterShallowColor = waterColor;
            }
        }
        time = 0f;
        totalTime = 0f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
    }

    private void Update()
    {
        if (GameManager.state == GameManager.GameState.Playing)
        {
            float num = 1f * timeSpeed / dayDuration;
            if (time > 0.5f)
            {
                num /= nightDuration;
            }
            float num2 = num * Time.deltaTime;
            time += num2;
            time %= 1f;
            totalTime += num2;
            if (alwaysDay)
            {
                time = 0.25f;
            }
            if (sun != null)
            {
                sun.rotation = Quaternion.Euler(new Vector3(time * 360f, 0f, 0f));
            }
            if (sky != null)
            {
                sky.mainTextureOffset = new Vector2(time - 0.25f, 0f);
            }
            SunLight();
            float num3 = EvaluateWaterColor((time + 0.75f) % 1f);
            Color fogColor = Color.Lerp(dayFog, nightFog, num3);
            if (MoveCamera.Instance != null && World.Instance != null && World.Instance.water != null && MoveCamera.Instance.transform.position.y < World.Instance.water.position.y)
            {
                RenderSettings.fogDensity = 0.015f;
                fogColor = waterFog;
            }
            else
            {
                RenderSettings.fogDensity = 0.0035f;
            }
            RenderSettings.fogColor = fogColor;
            if (skybox != null && skybox.HasProperty("_Exposure"))
            {
                skybox.SetFloat("_Exposure", 1f - num3);
            }
            float num4 = 0.65f - num3 * 0.45f;
            Color targetAmbient = new Color(num4 * 0.88f, num4 * 0.92f, num4);
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, targetAmbient, Time.deltaTime * 0.5f);
            RenderSettings.ambientLight = RenderSettings.ambientSkyColor;
            if (water != null && water.material != null)
            {
                Color value = waterColor * (1f - num3) + Color.black * num3;
                Color value2 = waterShallowColor * (1f - num3) + Color.black * num3;
                Material mat = water.material;
                if (mat.HasProperty("_ShallowColor"))
                {
                    mat.SetColor("_ShallowColor", value);
                }
                else if (mat.HasProperty("_BaseColor"))
                {
                    mat.SetColor("_BaseColor", value);
                }
                else if (mat.HasProperty("_Color"))
                {
                    mat.SetColor("_Color", value);
                }

                if (mat.HasProperty("_DeepColor"))
                {
                    mat.SetColor("_DeepColor", value2);
                }
            }
        }
    }

    private void SunLight()
    {
        if (sunLight == null || moonLight == null)
        {
            return;
        }
        if (time > 0.5f)
        {
            desiredSunlight = 0f;
        }
        else if (time < 0.5f && moonLight.intensity < 0.05f)
        {
            desiredSunlight = 0.6f;
        }
        if (sunLight.intensity < 0.05f && time > 0.5f && time < 0.75f)
        {
            desiredMoonlight = 0.28f;
        }
        else if (time > 0.97f || time < 0.5f)
        {
            desiredMoonlight = 0f;
        }
        sunLight.intensity = Mathf.Lerp(sunLight.intensity, desiredSunlight, Time.deltaTime * 1f);
        moonLight.intensity = Mathf.Lerp(moonLight.intensity, desiredMoonlight, Time.deltaTime * 1f);
    }

    private float EvaluateWaterColor(float x)
    {
        if (waterGraph == null)
        {
            return 0f;
        }
        return waterGraph.Evaluate(x);
    }
}