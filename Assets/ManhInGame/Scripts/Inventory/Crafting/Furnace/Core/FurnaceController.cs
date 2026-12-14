using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Nightfall.Crafting
{
    public enum FurnaceSlotKind
    {
        Ore,
        Fuel,
        Output
    }

    [Serializable]
    public sealed class FurnaceState
    {
        public int oreId, oreAmount, fuelId, fuelAmount, outputId, outputAmount, remainingFuelUses;
        public float progressSeconds;
    }

    public readonly struct SmeltingRecipeInfo
    {
        public readonly string inputCode;
        public readonly string outputCode;
        public readonly int inputId;
        public readonly int outputId;
        public readonly float seconds;

        public SmeltingRecipeInfo(string inputCode, string outputCode, int inputId, int outputId, float seconds)
        {
            this.inputCode = inputCode;
            this.outputCode = outputCode;
            this.inputId = inputId;
            this.outputId = outputId;
            this.seconds = seconds;
        }
    }

    [DisallowMultipleComponent]
    public sealed class FurnaceController : MonoBehaviour
    {
        [SerializeField] private TextAsset smeltingRecipesCsv;
        [SerializeField] private TextAsset furnaceFuelCsv;
        [SerializeField, Min(1)] private int slotCapacity = 64;
        [SerializeField] private bool simulateAutomatically = true;
        private struct Recipe { public int outputId; public float seconds; }
        private readonly Dictionary<int, Recipe> recipes = new Dictionary<int, Recipe>();
        private readonly List<SmeltingRecipeInfo> recipeInfos = new List<SmeltingRecipeInfo>();
        private readonly Dictionary<int, int> fuels = new Dictionary<int, int>();
        private FurnaceState state = new FurnaceState();
        private bool ready, badConfiguration, busy;
        public bool IsReady => ready;
        public TextAsset SmeltingRecipesCsv => smeltingRecipesCsv;
        public IReadOnlyList<SmeltingRecipeInfo> RecipeInfos => recipeInfos;
        public int OreId => state.oreId;
        public int OreAmount => state.oreAmount;
        public int FuelId => state.fuelId;
        public int FuelAmount => state.fuelAmount;
        public int OutputId => state.outputId;
        public int OutputAmount => state.outputAmount;
        public int RemainingFuelUses => state.remainingFuelUses;
        public float ProgressSeconds => state.progressSeconds;
        public float CurrentRecipeSeconds => recipes.TryGetValue(OreId, out var r) ? r.seconds : 0f;
        public float Progress01 => CurrentRecipeSeconds > 0f ? Mathf.Clamp01(ProgressSeconds / CurrentRecipeSeconds) : 0f;
        public event Action OnFurnaceChanged;
        public string Status
        {
            get
            {
                if (!ready) return badConfiguration ? "Invalid configuration" : "Initializing";
                if (state.oreAmount <= 0) return "Waiting for input (ore / meat / wood)";
                if (!recipes.TryGetValue(state.oreId, out var recipe)) return "Invalid input";
                if (state.outputAmount > 0 && state.outputId != recipe.outputId) return "Collect output first";
                if (state.outputAmount >= Capacity(recipe.outputId)) return "Output full";
                if (state.remainingFuelUses <= 0 && (state.fuelAmount <= 0 || !fuels.ContainsKey(state.fuelId))) return "Waiting for fuel";
                return "Smelting";
            }
        }

        // Initialize lazily after the actual local ItemDatabase is ready; simulation continues even when UI is closed.
        private void Update()
        {
            if (!ready && !badConfiguration) Initialize();
            if (ready && simulateAutomatically) Tick(Time.deltaTime);
        }

        // Assign data files to a newly spawned station or isolated test before initialization.
        public bool ConfigureTables(TextAsset recipesCsv, TextAsset fuelCsv)
        {
            if (ready || busy || OreAmount > 0 || FuelAmount > 0 || OutputAmount > 0 || RemainingFuelUses > 0) return false;
            smeltingRecipesCsv = recipesCsv; furnaceFuelCsv = fuelCsv; badConfiguration = false;
            return Initialize();
        }

        // Parse configured CSV files against current ItemCatalog definitions rather than legacy hardcoded numeric IDs.
        public bool Initialize()
        {
            if (ready) return true;
            if (ItemDatabase.Instance == null || !ItemDatabase.Instance.IsReady) return false;
            recipes.Clear(); recipeInfos.Clear(); fuels.Clear();
            try
            {
                if (smeltingRecipesCsv == null || furnaceFuelCsv == null) throw new FormatException("Assign SmeltingRecipes and FurnaceFuel CSV.");
                foreach (var row in Rows(smeltingRecipesCsv))
                {
                    if (row.Length != 3 || !float.TryParse(row[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) || !(seconds > 0f) || float.IsInfinity(seconds))
                        throw new FormatException("Invalid smelting recipe: " + string.Join(",", row));
                    int input = RequireId(row[0]), output = RequireId(row[1]);
                    if (input == output || recipes.ContainsKey(input)) throw new FormatException("Invalid or duplicate input: " + row[0]);
                    recipes.Add(input, new Recipe { outputId = output, seconds = seconds });
                    recipeInfos.Add(new SmeltingRecipeInfo(row[0], row[1], input, output, seconds));
                }
                foreach (var row in Rows(furnaceFuelCsv))
                {
                    if (row.Length != 2 || !int.TryParse(row[1], out int uses) || uses < 1 || uses > 100) throw new FormatException("Invalid fuel row.");
                    int id = RequireId(row[0]); if (fuels.ContainsKey(id)) throw new FormatException("Duplicate fuel: " + row[0]);
                    fuels.Add(id, uses);
                }
                if (recipes.Count == 0 || fuels.Count == 0) throw new FormatException("Empty furnace table.");
                ready = true; badConfiguration = false; return true;
            }
            catch (Exception e) { recipes.Clear(); fuels.Clear(); badConfiguration = true; Debug.LogError("[Furnace] " + e.Message, this); return false; }
        }

        public static List<SmeltingRecipeInfo> ParseRecipesForDisplay(TextAsset csv)
        {
            var list = new List<SmeltingRecipeInfo>();
            if (csv == null) return list;
            var catalog = ItemDatabase.Instance != null ? ItemDatabase.Instance.Catalog : null;
            foreach (var row in Rows(csv))
            {
                if (row.Length != 3) continue;
                if (!float.TryParse(row[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) || !(seconds > 0f)) continue;
                var inDef = catalog != null ? catalog.GetByCode(row[0]) : null;
                var outDef = catalog != null ? catalog.GetByCode(row[1]) : null;
                list.Add(new SmeltingRecipeInfo(row[0], row[1], inDef != null ? inDef.ItemId : 0, outDef != null ? outDef.ItemId : 0, seconds));
            }
            return list;
        }

        // Read simple project CSV rows, stripping BOM, whitespace and the header.
        private static IEnumerable<string[]> Rows(TextAsset csv)
        {
            var lines = csv.text.Replace("\r", "").TrimStart('\ufeff').Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var fields = lines[i].Split(','); for (int j = 0; j < fields.Length; j++) fields[j] = fields[j].Trim();
                yield return fields;
            }
        }

        // Resolve a known active catalog item code to its persistent numeric identity.
        private static int RequireId(string code)
        {
            var d = ItemDatabase.Instance.Catalog.GetByCode(code);
            if (d == null || !d.IsActive) throw new FormatException("Unknown or inactive item: " + code);
            return d.ItemId;
        }

        // Bound the furnace slot capacity by both station configuration and item-specific maximum stack.
        private int Capacity(int id)
        {
            var item = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(id) : null;
            return item != null ? Mathf.Min(slotCapacity, item.maxStack) : 0;
        }

        // Insert validated ore from an actual inventory slot, retaining the original stable item ID.
        public bool TryInsertOreFromSlot(int slotIndex, int amount = 1) => TryInsert(slotIndex, amount, true, out _);
        public bool TryInsertOreFromSlot(int slotIndex, int amount, out int inserted) => TryInsert(slotIndex, amount, true, out inserted);

        // Insert validated fuel from an actual inventory slot, rejecting non-fuel materials.
        public bool TryInsertFuelFromSlot(int slotIndex, int amount = 1) => TryInsert(slotIndex, amount, false, out _);
        public bool TryInsertFuelFromSlot(int slotIndex, int amount, out int inserted) => TryInsert(slotIndex, amount, false, out inserted);

        // Query slot contents and compatibility for unified Furnace <-> Inventory/Hotbar drag & drop.
        public bool IsValidForSlot(FurnaceSlotKind kind, int itemId)
        {
            if (!Initialize() || itemId <= 0) return false;
            if (kind == FurnaceSlotKind.Ore) return recipes.ContainsKey(itemId);
            if (kind == FurnaceSlotKind.Fuel) return fuels.ContainsKey(itemId);
            return false;
        }

        public void GetSlot(FurnaceSlotKind kind, out int itemId, out int amount)
        {
            switch (kind)
            {
                case FurnaceSlotKind.Ore:
                    itemId = state.oreId; amount = state.oreAmount; break;
                case FurnaceSlotKind.Fuel:
                    itemId = state.fuelId; amount = state.fuelAmount; break;
                default:
                    itemId = state.outputId; amount = state.outputAmount; break;
            }
        }

        private void SetSlotDirect(FurnaceSlotKind kind, int itemId, int amount)
        {
            if (amount <= 0) { itemId = 0; amount = 0; }
            switch (kind)
            {
                case FurnaceSlotKind.Ore:
                    if (state.oreId != itemId || amount == 0) state.progressSeconds = 0f;
                    state.oreId = itemId;
                    state.oreAmount = amount;
                    break;
                case FurnaceSlotKind.Fuel:
                    state.fuelId = itemId;
                    state.fuelAmount = amount;
                    break;
                default:
                    state.outputId = itemId;
                    state.outputAmount = amount;
                    break;
            }
        }

        /// <summary>
        /// Drop from an Inventory or Hotbar slot into Furnace Ore/Fuel slot.
        /// Supports Move (empty furnace slot), Merge (same item up to capacity), and Swap (different valid item on full-stack drop).
        /// </summary>
        public bool TryDropInventorySlotToFurnace(int slotIndex, FurnaceSlotKind kind, int maxAmount = int.MaxValue)
        {
            if (kind == FurnaceSlotKind.Output || !Initialize() || busy || maxAmount <= 0) return false;
            var inv = InventoryManager.Instance;
            if (inv == null || slotIndex < 0 || slotIndex >= inv.Slots.Count) return false;
            var invSlot = inv.Slots[slotIndex];
            if (invSlot == null || invSlot.isEmpty() || invSlot.Amount <= 0) return false;

            int incomingId = invSlot.ItemId;
            if (!IsValidForSlot(kind, incomingId)) return false;

            GetSlot(kind, out int existingId, out int existingAmount);

            // Empty or same item: delegate to normal move/merge logic.
            if (existingAmount <= 0 || existingId == incomingId)
            {
                return TryInsert(slotIndex, maxAmount, kind == FurnaceSlotKind.Ore, out _);
            }

            // Different valid item already in furnace slot -> allow clean full-stack Swap!
            if (maxAmount < invSlot.Amount) return false;
            int incomingCap = Capacity(incomingId);
            if (invSlot.Amount > incomingCap) return false;

            ItemData existingItemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(existingId) : null;
            if (existingItemData == null || existingAmount > Mathf.Max(1, existingItemData.maxStack)) return false;

            busy = true;
            try
            {
                int incomingAmt = invSlot.Amount;
                invSlot.ItemId = existingItemData.id;
                invSlot.ItemCode = existingItemData.itemCode;
                invSlot.ItemName = existingItemData.name;
                invSlot.Amount = existingAmount;
                invSlot.MaxStack = existingItemData.maxStack;
                invSlot.InitializeDurability(existingItemData);

                SetSlotDirect(kind, incomingId, incomingAmt);
            }
            finally { busy = false; }

            inv.NotifyChanged();
            OnFurnaceChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Drag FROM Furnace (Ore, Fuel, or Output) TO a specific Inventory or Hotbar slot.
        /// Supports Move (empty target), Merge (same item), and Swap (for Ore/Fuel when target holds a valid replacement).
        /// </summary>
        public bool TryTransferFurnaceSlotToInventorySlot(FurnaceSlotKind kind, int targetSlotIndex, int amount = int.MaxValue)
        {
            if (!Initialize() || busy || amount <= 0) return false;
            var inv = InventoryManager.Instance;
            if (inv == null || ItemDatabase.Instance == null || targetSlotIndex < 0 || targetSlotIndex >= inv.Slots.Count)
                return false;

            GetSlot(kind, out int fId, out int fAmount);
            if (fId <= 0 || fAmount <= 0) return false;

            ItemData fData = ItemDatabase.Instance.GetItemById(fId);
            if (fData == null) return false;

            InventorySlotData target = inv.Slots[targetSlotIndex];
            if (target == null) return false;

            int request = Mathf.Min(amount, fAmount);

            // Case 1: Empty target Inventory/Hotbar slot -> Move
            if (target.isEmpty())
            {
                int toMove = Mathf.Min(request, Mathf.Max(1, fData.maxStack));
                busy = true;
                try
                {
                    target.ItemId = fData.id;
                    target.ItemCode = fData.itemCode;
                    target.ItemName = fData.name;
                    target.Amount = toMove;
                    target.MaxStack = fData.maxStack;
                    target.InitializeDurability(fData);
                    SetSlotDirect(kind, fId, fAmount - toMove);
                }
                finally { busy = false; }
                inv.NotifyChanged();
                OnFurnaceChanged?.Invoke();
                return true;
            }

            // Case 2: Same item with stack room -> Merge
            if (target.ItemId == fId)
            {
                int room = target.MaxStack - target.Amount;
                if (room <= 0) return false;
                int toMove = Mathf.Min(request, room);
                busy = true;
                try
                {
                    target.Amount += toMove;
                    SetSlotDirect(kind, fId, fAmount - toMove);
                }
                finally { busy = false; }
                inv.NotifyChanged();
                OnFurnaceChanged?.Invoke();
                return true;
            }

            // Case 3: Different item -> allow Swap ONLY if dragging from Ore/Fuel and target item is valid for that slot.
            if (kind != FurnaceSlotKind.Output &&
                request >= fAmount &&
                IsValidForSlot(kind, target.ItemId) &&
                target.Amount <= Capacity(target.ItemId) &&
                fAmount <= Mathf.Max(1, fData.maxStack))
            {
                busy = true;
                try
                {
                    int targetId = target.ItemId;
                    int targetAmt = target.Amount;

                    target.ItemId = fData.id;
                    target.ItemCode = fData.itemCode;
                    target.ItemName = fData.name;
                    target.Amount = fAmount;
                    target.MaxStack = fData.maxStack;
                    target.InitializeDurability(fData);

                    SetSlotDirect(kind, targetId, targetAmt);
                }
                finally { busy = false; }
                inv.NotifyChanged();
                OnFurnaceChanged?.Invoke();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Move/Merge/Swap between Ore and Fuel slots (e.g. Wood is both a valid smelting input and a valid fuel).
        /// Supports partial/single-item transfers when amount &lt; fromAmt.
        /// </summary>
        public bool TryTransferBetweenFurnaceSlots(FurnaceSlotKind fromKind, FurnaceSlotKind toKind, int amount = int.MaxValue)
        {
            if (fromKind == toKind || toKind == FurnaceSlotKind.Output || !Initialize() || busy || amount <= 0)
                return false;

            GetSlot(fromKind, out int fromId, out int fromAmt);
            if (fromId <= 0 || fromAmt <= 0 || !IsValidForSlot(toKind, fromId))
                return false;

            GetSlot(toKind, out int toId, out int toAmt);
            int toCap = Capacity(fromId);
            if (toCap <= 0) return false;

            int request = Mathf.Min(amount, fromAmt);

            if (toAmt <= 0)
            {
                int moved = Mathf.Min(request, toCap);
                busy = true;
                try
                {
                    SetSlotDirect(toKind, fromId, moved);
                    SetSlotDirect(fromKind, fromId, fromAmt - moved);
                }
                finally { busy = false; }
                OnFurnaceChanged?.Invoke();
                return true;
            }

            if (toId == fromId)
            {
                int room = toCap - toAmt;
                if (room <= 0) return false;
                int moved = Mathf.Min(request, room);
                busy = true;
                try
                {
                    SetSlotDirect(toKind, toId, toAmt + moved);
                    SetSlotDirect(fromKind, fromId, fromAmt - moved);
                }
                finally { busy = false; }
                OnFurnaceChanged?.Invoke();
                return true;
            }

            if (fromKind != FurnaceSlotKind.Output && request >= fromAmt && IsValidForSlot(fromKind, toId) && toAmt <= Capacity(toId) && fromAmt <= toCap)
            {
                busy = true;
                try
                {
                    SetSlotDirect(toKind, fromId, fromAmt);
                    SetSlotDirect(fromKind, toId, toAmt);
                }
                finally { busy = false; }
                OnFurnaceChanged?.Invoke();
                return true;
            }

            return false;
        }

        // Insert validated ore or fuel directly from InventoryManager.CursorSlot (supports partial stack splits).
        public bool TryInsertOreFromCursor(int amount = int.MaxValue) => TryInsertFromCursor(amount, true);
        public bool TryInsertFuelFromCursor(int amount = int.MaxValue) => TryInsertFromCursor(amount, false);

        private bool TryInsertFromCursor(int amount, bool ore)
        {
            if (!Initialize() || busy || amount <= 0) return false;
            var inv = InventoryManager.Instance;
            if (inv == null || inv.CursorSlot == null || inv.CursorSlot.isEmpty()) return false;
            var cursor = inv.CursorSlot;
            int id = cursor.ItemId, current = ore ? state.oreId : state.fuelId, quantity = ore ? state.oreAmount : state.fuelAmount;
            if ((ore ? !recipes.ContainsKey(id) : !fuels.ContainsKey(id)) || (quantity > 0 && current != id)) return false;
            int room = Capacity(id) - quantity;
            if (room <= 0) return false;
            int toInsert = Mathf.Min(amount, cursor.Amount, room);
            if (toInsert <= 0) return false;
            busy = true;
            try
            {
                cursor.Amount -= toInsert;
                if (cursor.Amount <= 0) cursor.Clear();
                if (ore) { if (state.oreId != id) state.progressSeconds = 0f; state.oreId = id; state.oreAmount += toInsert; }
                else { state.fuelId = id; state.fuelAmount += toInsert; }
            }
            finally { busy = false; }
            inv.NotifyChanged();
            OnFurnaceChanged?.Invoke();
            return true;
        }

        // Transfer up to the remaining slot capacity once; partial insertion avoids rejecting full-stack drops.
        private bool TryInsert(int slotIndex, int amount, bool ore, out int inserted)
        {
            inserted = 0;
            if (!Initialize() || busy || amount <= 0) return false;
            var inv = InventoryManager.Instance;
            if (inv == null || slotIndex < 0 || slotIndex >= inv.Slots.Count) return false;
            var slot = inv.Slots[slotIndex]; if (slot.isEmpty()) return false;
            int id = slot.ItemId, current = ore ? state.oreId : state.fuelId, quantity = ore ? state.oreAmount : state.fuelAmount;
            if ((ore ? !recipes.ContainsKey(id) : !fuels.ContainsKey(id)) || (quantity > 0 && current != id)) return false;
            int room = Capacity(id) - quantity;
            if (room <= 0) return false;
            int toInsert = Mathf.Min(amount, slot.Amount, room);
            if (toInsert <= 0) return false;
            busy = true;
            try
            {
                if (!inv.RemoveItemAt(slotIndex, toInsert)) return false;
                if (ore) { if (state.oreId != id) state.progressSeconds = 0f; state.oreId = id; state.oreAmount += toInsert; }
                else { state.fuelId = id; state.fuelAmount += toInsert; }
                inserted = toInsert;
            }
            finally { busy = false; }
            OnFurnaceChanged?.Invoke(); return true;
        }

        // Check ore, available fuel and compatible output space before advancing progress.
        private bool CanProcess(out Recipe recipe)
        {
            recipe = default;
            return state.oreAmount > 0 && recipes.TryGetValue(state.oreId, out recipe) &&
                (state.remainingFuelUses > 0 || (state.fuelAmount > 0 && fuels.ContainsKey(state.fuelId))) &&
                (state.outputAmount == 0 || state.outputId == recipe.outputId) && state.outputAmount < Capacity(recipe.outputId);
        }

        // Simulate elapsed game time; blocked output or missing fuel never consumes ore or resets accumulated progress.
        public void Tick(float seconds)
        {
            if (!ready || busy || !(seconds > 0f) || float.IsInfinity(seconds)) return;
            bool changed = false;
            busy = true;
            try
            {
                // The slot limit bounds ordinary work; the loop cap protects the frame from malformed large delta values.
                int completed = 0;
                while (seconds > 0f && completed < 256 && CanProcess(out var recipe))
                {
                    float required = Mathf.Max(0f, recipe.seconds - state.progressSeconds);
                    if (seconds < required) { state.progressSeconds += seconds; changed = true; break; }
                    seconds -= required; state.progressSeconds = 0f;
                    if (state.remainingFuelUses == 0)
                    {
                        state.remainingFuelUses = fuels[state.fuelId]; state.fuelAmount--;
                        if (state.fuelAmount == 0) state.fuelId = 0;
                    }
                    state.remainingFuelUses--; state.oreAmount--;
                    if (state.oreAmount == 0) state.oreId = 0;
                    state.outputId = recipe.outputId; state.outputAmount++;
                    changed = true; completed++;
                }
            }
            finally { busy = false; }
            if (changed) OnFurnaceChanged?.Invoke();
        }

        // Transfer finished products into inventory (falling back to Hotbar slots if main inventory is full).
        public int TakeOutput(int amount = int.MaxValue)
        {
            if (!ready || busy || amount <= 0 || InventoryManager.Instance == null || ItemDatabase.Instance == null) return 0;
            if (state.outputId <= 0 || state.outputAmount <= 0) return 0;
            var data = ItemDatabase.Instance.GetItemById(state.outputId);
            if (data == null) return 0;
            int request = Mathf.Min(amount, state.outputAmount);
            busy = true;
            int moved = 0;
            try
            {
                var inv = InventoryManager.Instance;
                // AddItem prioritizes Inventory stacks -> Hotbar stacks -> empty Inventory -> empty Hotbar.
                int remaining = inv.AddItem(data, request);
                moved = request - Mathf.Clamp(remaining, 0, request);
                state.outputAmount -= moved;
                if (state.outputAmount == 0) state.outputId = 0;
            }
            finally { busy = false; }
            if (moved > 0) OnFurnaceChanged?.Invoke();
            return moved;
        }

        // Capture a copy of the complete workstation state for a world save.
        public FurnaceState Capture() => new FurnaceState
        {
            oreId = OreId,
            oreAmount = OreAmount,
            fuelId = FuelId,
            fuelAmount = FuelAmount,
            outputId = OutputId,
            outputAmount = OutputAmount,
            remainingFuelUses = RemainingFuelUses,
            progressSeconds = ProgressSeconds
        };

        // Validate three slots and progress atomically before restoring a stored furnace instance.
        public bool TryRestore(FurnaceState snapshot)
        {
            if (!Initialize() || busy || snapshot == null || !ValidSlot(snapshot.oreId, snapshot.oreAmount) || !ValidSlot(snapshot.fuelId, snapshot.fuelAmount) ||
                !ValidSlot(snapshot.outputId, snapshot.outputAmount) || snapshot.remainingFuelUses < 0 || !(snapshot.progressSeconds >= 0f) || float.IsInfinity(snapshot.progressSeconds)) return false;
            int maxUses = 0; foreach (int uses in fuels.Values) maxUses = Math.Max(maxUses, uses);
            if (snapshot.remainingFuelUses >= maxUses || (snapshot.oreAmount > 0 && !recipes.ContainsKey(snapshot.oreId)) ||
                (snapshot.fuelAmount > 0 && !fuels.ContainsKey(snapshot.fuelId))) return false;
            bool validOutput = snapshot.outputAmount == 0;
            foreach (var r in recipes.Values) if (r.outputId == snapshot.outputId) validOutput = true;
            if (!validOutput || (snapshot.oreAmount == 0 && snapshot.progressSeconds != 0f) ||
                (snapshot.oreAmount > 0 && snapshot.progressSeconds >= recipes[snapshot.oreId].seconds)) return false;
            state = new FurnaceState
            {
                oreId = snapshot.oreId,
                oreAmount = snapshot.oreAmount,
                fuelId = snapshot.fuelId,
                fuelAmount = snapshot.fuelAmount,
                outputId = snapshot.outputId,
                outputAmount = snapshot.outputAmount,
                remainingFuelUses = snapshot.remainingFuelUses,
                progressSeconds = snapshot.progressSeconds
            };
            OnFurnaceChanged?.Invoke(); return true;
        }

        // Accept only canonical empty slots or a positive known stack within capacity.
        private bool ValidSlot(int id, int amount) => amount == 0 ? id == 0 : amount > 0 && id > 0 && amount <= Capacity(id);
    }
}
