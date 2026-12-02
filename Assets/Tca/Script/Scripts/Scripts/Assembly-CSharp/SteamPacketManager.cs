using UnityEngine;

public class SteamPacketManager : MonoBehaviour
{
    public enum NetworkChannel
    {
        ToClient = 0,
        ToServer = 1
    }

    private void Start()
    {
        Object.DontDestroyOnLoad(base.gameObject);
        Server.InitializeServerPackets();
        LocalClient.InitializeClientData();
    }

    public static void CloseConnections()
    {
    }
}