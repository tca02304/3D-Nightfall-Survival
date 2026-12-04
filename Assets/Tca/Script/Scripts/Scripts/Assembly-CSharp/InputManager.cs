using UnityEngine;

public class InputManager : MonoBehaviour
{
	public static KeyCode forward = KeyCode.W;

	public static KeyCode backwards = KeyCode.S;

	public static KeyCode left = KeyCode.A;

	public static KeyCode right = KeyCode.D;

	public static KeyCode jump = KeyCode.Space;

	public static KeyCode sprint = KeyCode.LeftShift;

	public static KeyCode interact = KeyCode.E;

	public static KeyCode inventory = KeyCode.Tab;

	public static KeyCode map = KeyCode.M;

	public static KeyCode leftClick = KeyCode.Mouse0;

	public static KeyCode rightClick = KeyCode.Mouse1;

	private void Start()
	{
		Init();
	}

	private void Init()
	{
		if (SaveManager.Instance == null || SaveManager.Instance.state == null)
		{
			return;
		}
		PlayerSave s = SaveManager.Instance.state;
		if (s.forward != KeyCode.None) forward = s.forward;
		if (s.backwards != KeyCode.None) backwards = s.backwards;
		if (s.left != KeyCode.None) left = s.left;
		if (s.right != KeyCode.None) right = s.right;
		if (s.jump != KeyCode.None) jump = s.jump;
		if (s.sprint != KeyCode.None) sprint = s.sprint;
		if (s.interact != KeyCode.None) interact = s.interact;
		if (s.inventory != KeyCode.None) inventory = s.inventory;
		if (s.map != KeyCode.None) map = s.map;
		if (s.leftClick != KeyCode.None) leftClick = s.leftClick;
		if (s.rightClick != KeyCode.None) rightClick = s.rightClick;
	}
}
