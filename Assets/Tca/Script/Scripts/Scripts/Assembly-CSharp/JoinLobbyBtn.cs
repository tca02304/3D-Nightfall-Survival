using TMPro;
using UnityEngine;

public class JoinLobbyBtn : MonoBehaviour
{
    public TMP_InputField inputField;

    public void JoinLobby()
    {
        if (StatusMessage.Instance != null)
        {
            StatusMessage.Instance.DisplayMessage("Offline mode: Multiplayer lobbies are disabled.");
        }
    }
}