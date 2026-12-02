using TMPro;
using UnityEngine;

public class ServerSteam : MonoBehaviour
{
    public TMP_InputField steamIdField;

    public GameObject lobbyCamera;

    public void HostServer()
    {
    }

    public void ConnectToServer()
    {
    }

    public void HideCamera()
    {
        if (lobbyCamera != null)
        {
            lobbyCamera.SetActive(value: false);
        }
    }
}