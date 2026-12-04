using Unity.VisualScripting;
using UnityEngine;

public class AchievementDisplay : MonoBehaviour
{
    public enum WeaponType
    {
        Melee = 0,
        Ranged = 1,
        None = 2
    }

    public static AchievementDisplay Instance;

    private void Awake()
    {
        Instance = this;
    }

    public void Jump() { }
    public void OpenChest() { }
    public void StartBattleTotem() { }
    public void ReviveTeammate() { }
    public void MoveDistance(float dist) { }
    public void NewDay(int day) {
       
    }
    public void BeatGame(int difficulty) { }
    public void DamageDone(int dmg) { }
    public void TakeDamage(int dmg) { }
    public void BuildItem(int itemId) { }
    public void PickupPowerup(Powerup p) { }
    public void CraftItem(InventoryItem item) { }
    public void EatFood(InventoryItem item) { }
    public void WieldedWeapon(InventoryItem item) { }
    public void AddKill(WeaponType weapon, Mob mob) { }
    public void AddKill(int weapon, Mob mob) { }
    public void CheckGameOverAchievements(int winState) { }
}