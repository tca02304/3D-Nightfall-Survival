using UnityEngine;

public class AchievementManager : MonoBehaviour
{
    public static AchievementManager Instance;

    public InventoryItem[] gems;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            return;
        }
        Instance = this;
    }

    public bool CanUseAchievements()
    {
        return false;
    }

    public void CheckGameOverAchievements(int endState) { }

    public void LeaveMuck() { }

    public void AddKill(PlayerStatus.WeaponHitType type, Mob mob)
    {
        if (mob != null && !mob.countedKill)
        {
            mob.countedKill = true;
        }
    }

    public void StartBattleTotem() { }

    public void ReviveTeammate() { }

    public void AddDeath(PlayerStatus.DamageType deathCause) { }

    public void OpenChest() { }

    public void ItemCrafted(InventoryItem item, int craftAmount) { }

    public void BuildItem(int buildId) { }

    public void NewDay(int currentDay) { }

    public void WieldedWeapon(InventoryItem item) { }

    public void PickupPowerup(string powerupName) { }

    public void MoveDistance(int groundDist, int waterDist) { }

    public void EatFood(InventoryItem item) { }

    public void AddPlayerKill() { }

    public void Jump() { }

    public void PickupItem(InventoryItem item) { }

    public void Karlson() { }

    public void StartGame(GameSettings.Difficulty d) { }

    public void OpenChiefChest() { }
}