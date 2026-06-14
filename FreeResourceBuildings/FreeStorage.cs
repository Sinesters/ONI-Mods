using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUNING;
using UnityEngine;

namespace FreeResourceBuildings
{
	public class FreeStorage : KMonoBehaviour, ISim4000ms
	{


		private FilteredStorage filteredStorage;
		private TreeFilterable filter;
		[MyCmpReq]
		public Storage storage;

		public int singleItemCount = 10;
		public int elementCount = 100000;
		public int singleItemPerTick = 1;

		// When false the building is a pure source: dupes never haul items INTO it (no
		// StorageFetch delivery chores) — which matters because contents off-filter get
		// deleted, so deliveries would just destroy resources. Dupes can still take FROM it.
		protected virtual bool AcceptDeliveries => true;

		protected override void OnPrefabInit()
		{

			base.OnPrefabInit();

			if (AcceptDeliveries)
			{
				this.filteredStorage = new FilteredStorage(
					(KMonoBehaviour)this,
					(Tag[])null,
					(IUserControlledCapacity)null,
					false,
					Db.Get().ChoreTypes.StorageFetch
				);
			}

			filter = FindOrAdd<TreeFilterable>();

			filter.OnFilterChanged = (System.Action<HashSet<Tag>>)System.Delegate.Combine(filter.OnFilterChanged, new System.Action<HashSet<Tag>>(OnFilterChanged));

			storage.allowClearable = true;

		}

		Tag[] selectedTags = new Tag[] { };

		// Cap how many resources we actually spawn per 4s tick, and round-robin through the
		// selection, so a large filter ("select all") fills gradually and never spikes.
		private const int MaxSpawnsPerTick = 4;
		private int spawnCursor;

		private void OnFilterChanged(HashSet<Tag> tags)
		{
			if (!storage) return;

			selectedTags = tags?.ToArray() ?? new Tag[] { };
			var anim = this.GetComponent<KAnimControllerBase>();
			if (anim)
			{
				if (tags == null || selectedTags.Length == 0)
				{
					anim.Play((HashedString)"off");
				}
				else
				{
					anim.Play((HashedString)"on");
				}
			}

			var itemsToRemove = new List<UnityEngine.GameObject>();
			//removing
			foreach (var item in storage.items)
			{
				if (item && !selectedTags.Any(tag => item.HasTag(tag)))
				{
					itemsToRemove.Add(item);
				}

			}
			foreach (var item in itemsToRemove)
				item?.DeleteObject();

			// Don't spawn here. Spawning every newly selected resource synchronously in one
			// frame (e.g. "select all") spikes/crashes the game. Sim4000ms fills the storage
			// gradually and throttled instead.
		}

		// True only for real, storable resource items (ore, refined metals, manufactured
		// goods, food, etc.). Excludes geysers, comets, buildings and creatures — those
		// have no Pickupable/PrimaryElement and crash when instantiated standalone.
		private static bool IsStorableResource(GameObject prefab)
		{
			if ((Object)prefab == (Object)null)
				return false;
			if (prefab.GetComponent<Pickupable>() == null)
				return false;
			if (prefab.GetComponent<PrimaryElement>() == null)
				return false;
			var kpid = prefab.GetComponent<KPrefabID>();
			if (kpid != null && (kpid.HasTag(GameTags.Creature) || kpid.HasTag(GameTags.Egg)))
				return false;
			return true;
		}

		private List<GameObject> SpawnContents(string id, float quantity)
		{

			List<GameObject> result = new List<GameObject>();
			try
			{
				GameObject gameObject = (GameObject)null;
				GameObject prefab = Assets.GetPrefab((Tag)id);
				Element element = ElementLoader.GetElement(id.ToTag());
				Vector3 position = this.transform.position + Vector3.up / 2f;

				if (element == null && (Object)prefab != (Object)null)
				{
					// CRITICAL: only ever instantiate genuine storable resources. Some filter
					// tags resolve to world features (geysers, comets) or buildings/creatures;
					// instantiating those runs their OnSpawn out of context and hard-crashes the
					// game (e.g. LargeComet/Geyser NullReferenceException in GetTemplateBounds).
					if (!IsStorableResource(prefab))
						return result;
					for (var i = 0; i < singleItemPerTick; i++)
					{
						gameObject = Util.KInstantiate(prefab, position);
						if ((Object)gameObject != (Object)null)
						{
							//if (!this.facadeID.IsNullOrWhiteSpace())
							//	EquippableFacade.AddFacadeToEquippable(gameObject.GetComponent<Equippable>(), this.facadeID);
							gameObject.SetActive(true);
							result.Add(gameObject);
						}
					}

				}
				else if (element != null)
				{

					gameObject = element.substance.SpawnResource(position, quantity, element.defaultValues.temperature, byte.MaxValue, 0, forceTemperature: true);
					result.Add(gameObject);
				}
				else
					Debug.LogWarning((object)("Can't find spawnable thing from tag " + id));
				if (!((Object)gameObject != (Object)null))
					return result;

				if (gameObject) gameObject.SetActive(true);

			}
			catch (System.Exception e)
			{
				Debug.Log("ERROR SPAWNING ITEM [" + id + "," + quantity + "] (" + e.Message + ")");
			}
			return result;


		}

		protected override void OnSpawn()
		{
			base.OnSpawn();

			this.GetComponent<KAnimControllerBase>().Play((HashedString)"off");
			if (this.filteredStorage != null)
				this.filteredStorage.FilterChanged();
		}


		public bool IsRotten(GameObject item)
		{
			Rottable.Instance smi;
			if (!item) return false;
			smi = item.GetSMI<Rottable.Instance>();
			if (smi == null) return false;

			return smi.RotConstitutionPercentage <= 0.3f;
		}


		public void Sim4000ms(float dt)
		{
			// Nothing selected -> clear any leftovers and bail. Avoids per-tick allocations
			// and GameObject churn for empty / unconfigured containers.
			if (selectedTags == null || selectedTags.Length == 0)
			{
				if (storage.items.Count > 0)
				{
					var leftover = new List<GameObject>(storage.items);
					foreach (var item in leftover)
						item?.DeleteObject();
				}
				storage.capacityKg = 0f;
				return;
			}

			// Single pass over current contents: tally stock per selected tag and collect
			// anything that no longer matches the filter or has rotted.
			var massByTag = new Dictionary<Tag, float>();
			var countByTag = new Dictionary<Tag, int>();
			var massPerUnitByTag = new Dictionary<Tag, float>();
			List<GameObject> toRemove = null;

			// O(1)-per-item membership test instead of scanning the whole selection per item.
			var selectedSet = new HashSet<Tag>(selectedTags);

			foreach (var item in storage.items)
			{
				if (!item) continue;

				Tag match = MatchedTag(item, selectedSet);

				if (match == Tag.Invalid || IsRotten(item))
				{
					(toRemove ?? (toRemove = new List<GameObject>())).Add(item);
					continue;
				}

				var pe = item.GetComponent<PrimaryElement>();
				if (pe)
				{
					massByTag.TryGetValue(match, out var m);
					massByTag[match] = m + pe.Mass;
					if (!massPerUnitByTag.ContainsKey(match))
						massPerUnitByTag[match] = pe.MassPerUnit;
				}
				countByTag.TryGetValue(match, out var c);
				countByTag[match] = c + 1;
			}

			if (toRemove != null)
				foreach (var item in toRemove)
					item.DeleteObject();

			// Account capacity for every selected resource, but only spawn for up to
			// MaxSpawnsPerTick of them this tick (round-robin via spawnCursor), so a big
			// selection can't spawn hundreds of objects in a single frame.
			float capacity = 0f;
			int spawnsLeft = MaxSpawnsPerTick;
			int n = selectedTags.Length;
			for (int step = 0; step < n; step++)
			{
				Tag tag = selectedTags[(spawnCursor + step) % n];
				Element element = ElementLoader.GetElement(tag);
				if (element != null)
				{
					capacity += elementCount;
					if (spawnsLeft > 0)
					{
						massByTag.TryGetValue(tag, out var have);
						if (elementCount - have > 0.01f)
						{
							StoreSpawned(SpawnContents(tag.ToString(), elementCount - have));
							spawnsLeft--;
						}
					}
				}
				else
				{
					massPerUnitByTag.TryGetValue(tag, out var mpu);
					capacity += singleItemCount * (mpu > 0f ? mpu : 1f);
					if (spawnsLeft > 0)
					{
						countByTag.TryGetValue(tag, out var have);
						if (have < singleItemCount)
						{
							StoreSpawned(SpawnContents(tag.ToString(), singleItemCount));
							spawnsLeft--;
						}
					}
				}
			}

			// Advance the round-robin window so every resource eventually gets topped up.
			if (n > 0)
				spawnCursor = (spawnCursor + MaxSpawnsPerTick) % n;

			storage.capacityKg = capacity;
		}

		// Which selected tag this item counts as (its element tag, else its prefab tag), in O(1).
		private static Tag MatchedTag(GameObject item, HashSet<Tag> selected)
		{
			var pe = item.GetComponent<PrimaryElement>();
			if (pe != null && pe.Element != null && selected.Contains(pe.Element.tag))
				return pe.Element.tag;
			var kpid = item.GetComponent<KPrefabID>();
			if (kpid != null && selected.Contains(kpid.PrefabTag))
				return kpid.PrefabTag;
			return Tag.Invalid;
		}

		private void StoreSpawned(List<GameObject> spawned)
		{
			if (spawned == null) return;
			foreach (var go in spawned)
				if (go) storage.Store(go);
		}




	}
}
