using System;
using UnityEngine;

public class ClientSend : MonoBehaviour
{
    public static int packetsSent;

    public static int bytesSent;

    public static bool IsOnline()
    {
        return NetworkController.Instance != null && LocalClient.instance != null && LocalClient.instance.tcp != null && LocalClient.instance.tcp.socket != null && LocalClient.instance.tcp.socket.Connected;
    }

    private static void SendTCPData(Packet packet)
    {
        if (NetworkController.Instance == null || LocalClient.instance == null || LocalClient.instance.tcp == null || LocalClient.instance.tcp.socket == null || !LocalClient.instance.tcp.socket.Connected)
        {
            return;
        }
        bytesSent += packet.Length();
        packetsSent++;
        packet.WriteLength();
        if (NetworkController.Instance.networkType == NetworkController.NetworkType.Classic)
        {
            LocalClient.instance.tcp.SendData(packet);
        }
    }

    private static void SendUDPData(Packet packet)
    {
        if (NetworkController.Instance == null || LocalClient.instance == null || LocalClient.instance.udp == null || LocalClient.instance.udp.socket == null)
        {
            return;
        }
        bytesSent += packet.Length();
        packetsSent++;
        packet.WriteLength();
        if (NetworkController.Instance.networkType == NetworkController.NetworkType.Classic)
        {
            LocalClient.instance.udp.SendData(packet);
        }
    }

    public static void JoinLobby()
    {
        using (Packet packet = new Packet(2))
        {
            packet.Write("Player");
            SendTCPData(packet);
        }
    }

    public static void StartedLoading()
    {
        using (Packet packet = new Packet(33))
        {
            SendTCPData(packet);
        }
    }

    public static void PlayerFinishedLoading()
    {
        using (Packet packet = new Packet(29))
        {
            SendTCPData(packet);
        }
    }

    public static void WelcomeReceived(int id, string username)
    {
        using (Packet packet = new Packet(1))
        {
            packet.Write(id);
            packet.Write(username);
            Color blue = Color.blue;
            packet.Write(blue.r);
            packet.Write(blue.g);
            packet.Write(blue.b);
            SendTCPData(packet);
        }
    }

    public static void PlayerPosition(Vector3 pos)
    {
        try
        {
            using (Packet packet = new Packet(3))
            {
                packet.Write(pos);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerHp(int hp, int maxHp)
    {
        try
        {
            using (Packet packet = new Packet(26))
            {
                packet.Write(hp);
                packet.Write(maxHp);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerDied(int damageFromPlayer = -1)
    {
        if (!IsOnline())
        {
            int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
            Vector3 pos = PlayerMovement.Instance != null ? PlayerMovement.Instance.transform.position : Vector3.zero;
            if (Server.clients != null && Server.clients.TryGetValue(localId, out var client) && client?.player?.stats != null && client.player.stats.ContainsKey("Deaths"))
            {
                client.player.stats["Deaths"]++;
            }
            if (GameManager.instance != null)
            {
                GameManager.instance.KillPlayer(localId, pos);
                GameManager.instance.CheckIfGameOver();
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(27))
            {
                packet.Write(damageFromPlayer);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void RevivePlayer(int revivePlayerId, int objectId = -1, bool grave = false)
    {
        try
        {
            using (Packet packet = new Packet(31))
            {
                packet.Write(revivePlayerId);
                packet.Write(grave);
                packet.Write(objectId);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerRotation(float yOrientation, float xOrientation)
    {
        try
        {
            using (Packet packet = new Packet(4))
            {
                packet.Write(yOrientation);
                packet.Write(xOrientation);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerKilled(Vector3 position, int killedID)
    {
        try
        {
            using (Packet packet = new Packet(7))
            {
                MonoBehaviour.print("sending killed info");
                packet.Write(position);
                packet.Write(killedID);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerHit(int damage, int hurtPlayer, float sharpness, int hitEffect, Vector3 pos)
    {
        if (!IsOnline())
        {
            int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
            if (hurtPlayer == localId && PlayerStatus.Instance != null)
            {
                int finalDamage = damage;
                if (GameManager.instance != null)
                {
                    finalDamage = (int)((float)finalDamage * GameManager.instance.MobDamageMultiplier());
                    float defense = PowerupInventory.Instance != null ? PowerupInventory.Instance.GetDefenseMultiplier(null) : 0f;
                    if (Server.clients != null && Server.clients.ContainsKey(localId) && Server.clients[localId]?.player != null)
                    {
                        defense += (float)Server.clients[localId].player.totalArmor;
                    }
                    finalDamage = GameManager.instance.CalculateDamage(finalDamage, defense, sharpness, 0.5f);
                    if (finalDamage > 0)
                    {
                        GameManager.instance.damageTaken = true;
                    }
                }
                PlayerStatus.Instance.DealDamage(finalDamage, 1, ignoreProtection: false, hurtPlayer);
                if (GameManager.players != null && GameManager.players.ContainsKey(hurtPlayer) && GameManager.players[hurtPlayer] != null && GameManager.players[hurtPlayer].hitable != null)
                {
                    GameManager.players[hurtPlayer].hitable.Damage(finalDamage, hurtPlayer, hitEffect, pos);
                }
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(20))
            {
                packet.Write(damage);
                packet.Write(hurtPlayer);
                packet.Write(sharpness);
                packet.Write(hitEffect);
                packet.Write(pos);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void ShootArrow(Vector3 pos, Vector3 rot, float force, int projectileId)
    {
        try
        {
            using (Packet packet = new Packet(28))
            {
                packet.Write(pos);
                packet.Write(rot);
                packet.Write(force);
                packet.Write(projectileId);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void DropItem(int itemID, int amount)
    {
        if (!IsOnline())
        {
            if (ItemManager.Instance != null)
            {
                int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
                ItemManager.Instance.DropItem(localId, itemID, amount, ItemManager.Instance.GetNextId());
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(10))
            {
                MonoBehaviour.print("sending drop item requesty");
                packet.Write(itemID);
                packet.Write(amount);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void DropItemAtPosition(int itemID, int amount, Vector3 pos)
    {
        if (!IsOnline())
        {
            if (ItemManager.Instance != null)
            {
                ItemManager.Instance.DropItemAtPosition(itemID, amount, pos, ItemManager.Instance.GetNextId());
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(11))
            {
                packet.Write(itemID);
                packet.Write(amount);
                packet.Write(pos);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PickupItem(int itemID)
    {
        if (!IsOnline())
        {
            if (ItemManager.Instance != null && ItemManager.Instance.list.ContainsKey(itemID))
            {
                Item component = ItemManager.Instance.list[itemID].GetComponent<Item>();
                if (component != null)
                {
                    if ((bool)component.powerup)
                    {
                        if (GameManager.instance != null) GameManager.instance.powerupsPickedup = true;
                        if (PowerupInventory.Instance != null) PowerupInventory.Instance.AddPowerup(component.powerup.name, component.powerup.id, itemID);
                    }
                    else if ((bool)component.item && InventoryUI.Instance != null)
                    {
                        InventoryUI.Instance.AddItemToInventory(component.item);
                    }
                }
                ItemManager.Instance.PickupItem(itemID);
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(12))
            {
                packet.Write(itemID);
                SendTCPData(packet);
                MonoBehaviour.print("sending pickup now from: " + LocalClient.instance.myId);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PickupInteract(int objectId)
    {
        if (!IsOnline())
        {
            if (ResourceManager.Instance != null && ResourceManager.Instance.list.ContainsKey(objectId))
            {
                Interactable componentInChildren = ResourceManager.Instance.list[objectId].GetComponentInChildren<Interactable>();
                if (componentInChildren != null)
                {
                    componentInChildren.LocalExecute();
                    componentInChildren.AllExecute();
                    componentInChildren.ServerExecute(0);
                }
                ResourceManager.Instance.RemoveInteractItem(objectId);
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(19))
            {
                packet.Write(objectId);
                SendTCPData(packet);
                MonoBehaviour.print("sending pickup interact now from: " + LocalClient.instance.myId);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerHitObject(int damage, int objectID, int hitEffect, Vector3 pos, int weaponHitType)
    {
        if (!IsOnline())
        {
            if (ResourceManager.Instance != null && ResourceManager.Instance.list.ContainsKey(objectID) && ResourceManager.Instance.list[objectID] != null)
            {
                Hitable component = ResourceManager.Instance.list[objectID].GetComponentInChildren<Hitable>();
                if (component != null && component.hp > 0)
                {
                    int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
                    int newHp = component.hp - damage;
                    if (newHp <= 0 && component is HitableResource hitableResource)
                    {
                        LootExtra.CheckDrop(localId, hitableResource);
                    }
                    component.hp = component.Damage(newHp, localId, hitEffect, pos);
                    PlayerStatus.WeaponHitType hitType = (PlayerStatus.WeaponHitType)weaponHitType;
                    if (GameManager.instance != null && hitType != PlayerStatus.WeaponHitType.Rock && hitType != PlayerStatus.WeaponHitType.Undefined)
                    {
                        GameManager.instance.onlyRock = false;
                    }
                }
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(14))
            {
                packet.Write(damage);
                packet.Write(objectID);
                packet.Write(hitEffect);
                packet.Write(pos);
                packet.Write(weaponHitType);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void SpawnEffect(int effectId, Vector3 pos)
    {
        if (!IsOnline())
        {
            return;
        }
        try
        {
            using (Packet packet = new Packet(30))
            {
                packet.Write(effectId);
                packet.Write(pos);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void WeaponInHand(int itemID)
    {
        try
        {
            using (Packet packet = new Packet(13))
            {
                packet.Write(itemID);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void SendArmor(int armorSlot, int itemId)
    {
        try
        {
            using (Packet packet = new Packet(25))
            {
                packet.Write(armorSlot);
                packet.Write(itemId);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void AnimationUpdate(OnlinePlayer.SharedAnimation animation, bool b)
    {
        try
        {
            using (Packet packet = new Packet(15))
            {
                packet.Write((int)animation);
                packet.Write(b);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void RequestBuild(int itemId, Vector3 pos, int yRot)
    {
        if (!IsOnline())
        {
            if (ItemManager.Instance != null && ItemManager.Instance.allItems.ContainsKey(itemId) && BuildManager.Instance != null && ResourceManager.Instance != null)
            {
                InventoryItem item = ItemManager.Instance.allItems[itemId];
                bool isChestLike = item.type == InventoryItem.ItemType.Storage || (item.prefab != null && item.prefab.GetComponentInChildren<Chest>() != null);
                int nextId = isChestLike
                    ? ResourceManager.Instance.GetNextId()
                    : BuildManager.Instance.GetNextBuildId();
                int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
                BuildManager.Instance.BuildItem(localId, itemId, nextId, pos, yRot);
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(16))
            {
                packet.Write(itemId);
                packet.Write(pos);
                packet.Write(yRot);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void RequestChest(int chestId, bool use)
    {
        if (!IsOnline())
        {
            if (ChestManager.Instance != null && ChestManager.Instance.chests.ContainsKey(chestId))
            {
                ChestManager.Instance.UseChest(chestId, use);
                if (use && OtherInput.Instance != null)
                {
                    if (OtherInput.Instance.currentChest != null)
                    {
                        ChestManager.Instance.UseChest(OtherInput.Instance.currentChest.id, inUse: false);
                        OtherInput.Instance.currentChest = null;
                    }
                    OtherInput.Instance.currentChest = ChestManager.Instance.chests[chestId];
                    OtherInput.CraftingState state = ChestManager.Instance.chests[chestId].GetComponentInChildren<ChestInteract>().state;
                    OtherInput.Instance.ToggleInventory(state);
                }
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(17))
            {
                packet.Write(chestId);
                packet.Write(use);
                MonoBehaviour.print($"sending new request to chest{chestId}, use: {use}");
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.LogError(message);
        }
    }

    public static void ChestUpdate(int chestId, int cellId, int itemId, int amount)
    {
        if (ChestManager.Instance == null || ChestManager.Instance.chests == null || !ChestManager.Instance.chests.ContainsKey(chestId))
        {
            return;
        }
        if (!IsOnline())
        {
            ChestManager.Instance.UpdateChest(chestId, cellId, itemId, amount);
            return;
        }
        ChestManager.Instance.SendChestUpdate(chestId, cellId);
        ChestManager.Instance.chests[chestId].UpdateCraftables();
        try
        {
            using (Packet packet = new Packet(18))
            {
                packet.Write(chestId);
                packet.Write(cellId);
                packet.Write(itemId);
                packet.Write(amount);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PingServer()
    {
        try
        {
            using (Packet packet = new Packet(6))
            {
                packet.Write(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerDisconnect()
    {
        try
        {
            using (Packet packet = new Packet(5))
            {
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void StartCombatShrine(int shrineId)
    {
        if (!IsOnline())
        {
            if (ResourceManager.Instance != null && ResourceManager.Instance.list.ContainsKey(shrineId))
            {
                Interactable componentInChildren = ResourceManager.Instance.list[shrineId].GetComponentInChildren<Interactable>();
                if (componentInChildren != null && !componentInChildren.IsStarted())
                {
                    componentInChildren.LocalExecute();
                    componentInChildren.ServerExecute(0);
                }
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(22))
            {
                packet.Write(shrineId);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void Interact(int objectId)
    {
        if (!IsOnline())
        {
            if (ResourceManager.Instance != null && ResourceManager.Instance.list.ContainsKey(objectId) && ResourceManager.Instance.list[objectId] != null)
            {
                Interactable componentInChildren = ResourceManager.Instance.list[objectId].GetComponentInChildren<Interactable>();
                if (componentInChildren != null && !componentInChildren.IsStarted())
                {
                    int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
                    componentInChildren.LocalExecute();
                    componentInChildren.ServerExecute(localId);
                    componentInChildren.AllExecute();
                }
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(32))
            {
                packet.Write(objectId);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerDamageMob(int mobId, int damage, float sharpness, int hitEffect, Vector3 pos, int hitWeaponType = 0)
    {
        if (!IsOnline())
        {
            if (MobManager.Instance != null && MobManager.Instance.mobs.ContainsKey(mobId))
            {
                Mob mob = MobManager.Instance.mobs[mobId];
                if (mob != null)
                {
                    HitableMob component = mob.GetComponent<HitableMob>();
                    if (component != null && component.hp > 0 && GameManager.instance != null)
                    {
                        float sharpDefense = component.mob.mobType.sharpDefense;
                        float defense = component.mob.mobType.defense;
                        int finalDamage = GameManager.instance.CalculateDamage(damage, defense, sharpness, sharpDefense);
                        int newHp = Mathf.Min(component.hp - finalDamage, component.maxHp);
                        if (newHp <= 0)
                        {
                            newHp = 0;
                            float buffMultiplier = mob.IsBuff() ? 1.25f : 1f;
                            LootExtra.DropMobLoot(component.transform, component.dropTable, 0, buffMultiplier);
                            if (mob.bossType != Mob.BossType.None)
                            {
                                LootExtra.BossLoot(component.transform, mob.bossType);
                            }
                        }
                        component.hp = component.Damage(newHp, 0, hitEffect, pos);
                        float knockbackMultiplier = PowerupInventory.Instance != null ? PowerupInventory.Instance.GetKnockbackMultiplier(null) : 0f;
                        if (((float)finalDamage / (float)mob.hitable.maxHp > mob.mobType.knockbackThreshold || knockbackMultiplier > 0f) && newHp > 0 && PlayerMovement.Instance != null)
                        {
                            Vector3 dir = VectorExtensions.XZVector(component.transform.position - PlayerMovement.Instance.transform.position).normalized;
                            mob.Knockback(dir);
                        }
                    }
                }
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(21))
            {
                packet.Write(mobId);
                packet.Write(damage);
                packet.Write(sharpness);
                packet.Write(hitEffect);
                packet.Write(pos);
                packet.Write(hitWeaponType);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void SendChatMessage(string msg)
    {
        if (!IsOnline())
        {
            if (ChatBox.Instance != null)
            {
                int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
                string playerName = (GameManager.players != null && GameManager.players.ContainsKey(localId) && GameManager.players[localId] != null)
                    ? GameManager.players[localId].username
                    : "Player";
                ChatBox.Instance.AppendMessage(localId, msg, playerName);
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(23))
            {
                packet.Write(msg);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void PlayerPing(Vector3 pos)
    {
        try
        {
            using (Packet packet = new Packet(24))
            {
                packet.Write(pos);
                SendUDPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }

    public static void SendShipStatus(Boat.BoatPackets boatPacket, int interactId = -1)
    {
        if (!IsOnline())
        {
            if (Boat.Instance != null)
            {
                Boat.Instance.UpdateShipStatus(boatPacket, interactId);
            }
            return;
        }
        try
        {
            using (Packet packet = new Packet(34))
            {
                packet.Write((int)boatPacket);
                packet.Write(interactId);
                SendTCPData(packet);
            }
        }
        catch (Exception message)
        {
            Debug.Log(message);
        }
    }
}