using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AchievementPrefab : MonoBehaviour
{
    public RawImage img;

    public TextMeshProUGUI title;

    public TextMeshProUGUI desc;

    public void SetAchievement(string achievementName, string description)
    {
        if (title != null)
        {
            title.text = achievementName;
        }
        if (desc != null)
        {
            desc.text = description;
        }
    }
}