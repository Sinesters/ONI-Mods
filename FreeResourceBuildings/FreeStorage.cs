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
		protected override void OnPrefabInit()
		{

			base.OnPrefabInit();

			this.filteredStorage = new FilteredStorage(
				(KMonoBehaviour)this, 
				(Tag[])null, 
				(IUserControlledCapacity)null, 
				false, 
				Db.Get().ChoreTypes.StorageFetch
			);

			filter = FindOrAdd<TreeFilterable>();

			filter.OnFilterChanged = (System.Action<HashSet<Tag>>)System.Delegate.Combine(filter.OnFilterChanged, new System.Action<HashSet<Tag>>(OnFilterChanged));

			storage.allowClearable = true;

		}

		Tag[] selectedTags = new Tag[] { };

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

			if (storage && storage.items != null)
				foreach (var tag in tags)
				{
					if (!storage.items.Any(item => item.HasTag(tag)))
					{


						var gos = SpawnContents(tag.ToString(), elementCount);
						foreach (var go in gos)
							storage.Store(go);
					}
				}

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

			foreach (var item in storage.items)
			{
				if (!item) continue;

				Tag match = Tag.Invalid;
				for (int i = 0; i < selectedTags.Length; i++)
				{
					if (item.HasTag(selectedTags[i])) { match = selectedTags[i]; break; }
				}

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

			// Top each selected resource up to its target, spawning only what's missing.
			float capacity = 0f;
			foreach (var tag in selectedTags)
			{
				Element element = ElementLoader.GetElement(tag);
				if (element != null)
				{
					capacity += elementCount;
					massByTag.TryGetValue(tag, out var have);
					float deficit = elementCount - have;
					if (deficit > 0.01f)
						StoreSpawned(SpawnContents(tag.ToString(), deficit));
				}
				else
				{
					massPerUnitByTag.TryGetValue(tag, out var mpu);
					capacity += singleItemCount * (mpu > 0f ? mpu : 1f);
					countByTag.TryGetValue(tag, out var have);
					if (have < singleItemCount)
						StoreSpawned(SpawnContents(tag.ToString(), singleItemCount));
				}
			}

			storage.capacityKg = capacity;
		}

		private void StoreSpawned(List<GameObject> spawned)
		{
			if (spawned == null) return;
			foreach (var go in spawned)
				if (go) storage.Store(go);
		}




	}
}
