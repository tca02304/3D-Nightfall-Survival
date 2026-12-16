using System.Collections.Generic;
using UnityEngine;

public class OtherInput : MonoBehaviour
{
	public enum CraftingState
	{
		Inventory = 0,
		Workbench = 1,
		Anvil = 2,
		Cauldron = 3,
		Fletch = 4,
		Furnace = 5,
		Chest = 6
	}

	public InventoryExtensions handcrafts;

	public InventoryExtensions furnace;

	public InventoryExtensions workbench;

	public InventoryExtensions anvil;

	public InventoryExtensions fletch;

	public InventoryExtensions chest;

	public InventoryExtensions cauldron;

	public GameObject hotbar;

	public GameObject crosshair;

	public static bool lockCamera;

	private InventoryExtensions _currentCraftingUiMenu;

	public Chest currentChest;

	private Dictionary<int, bool> chestsOpened;

	public static OtherInput Instance;

	public GameObject pauseUi;

	public GameObject settingsUi;

	public UiSfx UiSfx;

	public RectTransform craftingOverlay;

	public CraftingState craftingState { get; set; }

	public bool paused { get; set; }

	private void Awake()
	{
		Instance = this;
		lockCamera = false;
		paused = false;
		chestsOpened = new Dictionary<int, bool>();
		if (furnace is FurnaceUI fUi && FurnaceUI.Instance == null)
		{
			FurnaceUI.Instance = fUi;
		}
		if (cauldron is CauldronUI cUi && CauldronUI.Instance == null)
		{
			CauldronUI.Instance = cUi;
		}
	}

	public void Unpause()
	{
		if (GameManager.gameSettings == null || GameManager.gameSettings.multiplayer == GameSettings.Multiplayer.Off)
		{
			Time.timeScale = 1f;
		}
		Cursor.visible = false;
		Cursor.lockState = CursorLockMode.Locked;
		paused = false;
		if (pauseUi != null)
		{
			pauseUi.SetActive(value: false);
		}
	}

	public void Pause()
	{
		if (GameManager.gameSettings == null || GameManager.gameSettings.multiplayer == GameSettings.Multiplayer.Off)
		{
			Time.timeScale = 0f;
		}
		Cursor.visible = true;
		Cursor.lockState = CursorLockMode.None;
		paused = true;
		if (pauseUi != null)
		{
			pauseUi.SetActive(value: true);
		}
	}

	public bool OtherUiActive()
	{
		if ((pauseUi != null && pauseUi.activeInHierarchy) || (settingsUi != null && settingsUi.activeInHierarchy))
		{
			return true;
		}
		if (ChatBox.Instance != null && ChatBox.Instance.typing)
		{
			return true;
		}
		if (Map.Instance != null && Map.Instance.active)
		{
			return true;
		}
		if ((RespawnTotemUI.Instance != null && RespawnTotemUI.Instance.root != null && RespawnTotemUI.Instance.root.activeInHierarchy) || (TraderUI.Instance != null && TraderUI.Instance.root != null && TraderUI.Instance.root.activeInHierarchy))
		{
			return true;
		}
		if (InventoryUI.Instance != null && InventoryUI.Instance.gameObject.activeInHierarchy && craftingState != CraftingState.Inventory)
		{
			return true;
		}
		return false;
	}

	private void Update()
	{
		if (GameManager.state == GameManager.GameState.GameOver)
		{
			return;
		}
		if ((pauseUi != null && pauseUi.activeInHierarchy) || (settingsUi != null && settingsUi.activeInHierarchy))
		{
			if (Input.GetKeyDown(KeyCode.Escape))
			{
				if (settingsUi != null && settingsUi.activeInHierarchy)
				{
					settingsUi.SetActive(value: false);
					if (pauseUi != null)
					{
						pauseUi.SetActive(value: true);
					}
				}
				else
				{
					Unpause();
				}
			}
		}
		else
		{
			if ((RespawnTotemUI.Instance != null && RespawnTotemUI.Instance.root != null && RespawnTotemUI.Instance.root.activeInHierarchy) || (TraderUI.Instance != null && TraderUI.Instance.root != null && TraderUI.Instance.root.activeInHierarchy) || (ChatBox.Instance != null && ChatBox.Instance.typing))
			{
				return;
			}
			if (Input.GetKeyDown(InputManager.map) && Map.Instance != null)
			{
				Map.Instance.ToggleMap();
			}
			if (Map.Instance != null && Map.Instance.active)
			{
				return;
			}
			if (Input.GetKeyDown(InputManager.inventory) && (PlayerStatus.Instance == null || !PlayerStatus.Instance.IsPlayerDead()))
			{
				ToggleInventory(CraftingState.Inventory);
			}
			if (Input.GetButton("Cancel") && InventoryUI.Instance != null && InventoryUI.Instance.gameObject.activeInHierarchy)
			{
				ToggleInventory(CraftingState.Inventory);
				return;
			}
			if (Input.GetKeyDown(InputManager.interact) && DetectInteractables.Instance != null)
			{
				DetectInteractables.Instance.currentInteractable?.Interact();
			}
			if (Input.GetKeyDown(KeyCode.Escape))
			{
				Pause();
			}
		}
	}

	public void ToggleInventory(CraftingState state)
	{
		if (InventoryUI.Instance == null)
		{
			return;
		}
		craftingState = state;
		InventoryUI.Instance.ToggleInventory();
		lockCamera = InventoryUI.Instance.gameObject.activeInHierarchy;
		if (InventoryUI.Instance.gameObject.activeInHierarchy)
		{
			if (UiSfx != null) UiSfx.PlayInventory(open: true);
			Cursor.visible = true;
			Cursor.lockState = CursorLockMode.None;
			if (crosshair != null) crosshair.SetActive(value: false);
			if (hotbar != null) hotbar.SetActive(value: false);
			FindCurrentCraftingState();
			InventoryUI.Instance.CraftingUi = _currentCraftingUiMenu;
			if (_currentCraftingUiMenu != null)
			{
				_currentCraftingUiMenu.gameObject.SetActive(value: true);
				_currentCraftingUiMenu.UpdateCraftables();
			}
			CheckStationUnlock();
			CenterInventory();
		}
		else
		{
			if (UiSfx != null) UiSfx.PlayInventory(open: false);
			Cursor.visible = false;
			Cursor.lockState = CursorLockMode.Locked;
			if (crosshair != null) crosshair.SetActive(value: true);
			if (hotbar != null) hotbar.SetActive(value: true);
			InventoryUI.Instance.CraftingUi = null;
			if (_currentCraftingUiMenu != null)
			{
				_currentCraftingUiMenu.gameObject.SetActive(value: false);
			}
			_currentCraftingUiMenu = null;
			if ((bool)currentChest)
			{
				MonoBehaviour.print("closing chest");
				ClientSend.RequestChest(currentChest.id, use: false);
				state = CraftingState.Inventory;
				currentChest = null;
			}
			if (ItemInfo.Instance != null)
			{
				ItemInfo.Instance.Fade(0f, 0f);
			}
		}
		switch (state)
		{
		case CraftingState.Chest:
		{
			if (chest == null || currentChest == null) break;
			bool addMap = false;
			if ((bool)Boat.Instance && !chestsOpened.ContainsKey(currentChest.id) && Boat.Instance.status == Boat.BoatStatus.Hidden)
			{
				chestsOpened.Add(currentChest.id, value: true);
				if (currentChest.transform.root.GetComponent<BuildInfo>() == null)
				{
					addMap = true;
				}
				else
				{
					Debug.Log("Player-built chest does not grant boat map");
				}
			}
			((ChestUI)chest).CopyChest(currentChest, addMap);
			break;
		}
		case CraftingState.Furnace:
			if (furnace != null && currentChest != null)
			{
				((FurnaceUI)furnace).CopyChest(currentChest);
			}
			break;
		case CraftingState.Cauldron:
			if (cauldron != null && currentChest != null)
			{
				((CauldronUI)cauldron).CopyChest(currentChest);
			}
			break;
		}
	}

	private void CenterInventory()
	{
		if (!_currentCraftingUiMenu)
		{
			Debug.LogError("no current ui menu");
			return;
		}
		float y = _currentCraftingUiMenu.GetComponent<RectTransform>().sizeDelta.y;
		float num = 400f - y;
		craftingOverlay.offsetMax = new Vector2(0f, 0f - num);
	}

	public bool IsAnyMenuOpen()
	{
		if (InventoryUI.Instance != null && InventoryUI.Instance.gameObject.activeInHierarchy)
		{
			return true;
		}
		return false;
	}

	private void CheckStationUnlock()
	{
		int stationId = GetStationId();
		if (stationId != -1 && UiEvents.Instance != null)
		{
			UiEvents.Instance.StationUnlock(stationId);
		}
	}

	private int GetStationId()
	{
		if (ItemManager.Instance == null)
		{
			return -1;
		}
		switch (craftingState)
		{
		case CraftingState.Workbench:
			return ItemManager.Instance.GetItemByName("Workbench")?.id ?? -1;
		case CraftingState.Furnace:
			return ItemManager.Instance.GetItemByName("Furnace")?.id ?? -1;
		case CraftingState.Anvil:
			return ItemManager.Instance.GetItemByName("Anvil")?.id ?? -1;
		case CraftingState.Fletch:
			return ItemManager.Instance.GetItemByName("Fletching Table")?.id ?? -1;
		case CraftingState.Cauldron:
			return ItemManager.Instance.GetItemByName("Cauldron")?.id ?? -1;
		default:
			return -1;
		}
	}

	private void FindCurrentCraftingState()
	{
		switch (craftingState)
		{
		case CraftingState.Inventory:
			_currentCraftingUiMenu = handcrafts;
			break;
		case CraftingState.Workbench:
			_currentCraftingUiMenu = workbench;
			break;
		case CraftingState.Furnace:
			_currentCraftingUiMenu = furnace;
			break;
		case CraftingState.Anvil:
			_currentCraftingUiMenu = anvil;
			break;
		case CraftingState.Fletch:
			_currentCraftingUiMenu = fletch;
			break;
		case CraftingState.Cauldron:
			_currentCraftingUiMenu = cauldron;
			break;
		case CraftingState.Chest:
			_currentCraftingUiMenu = chest;
			break;
		}
	}
}
