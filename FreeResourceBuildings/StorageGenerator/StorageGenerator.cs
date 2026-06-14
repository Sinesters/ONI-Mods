using FreeResourceBuildingsPatches;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUNING;
using UnityEngine;

namespace FreeResourceBuildings
{
	public class StorageGenerator : FreeStorage
	{
		// Discovery is global, so it only needs to run once per session no matter how
		// many magic storages are placed.
		private static bool s_discovered;

		protected override void OnSpawn()
		{
			base.OnSpawn();

			// When OFF, nothing is auto-populated: containers only show resources the
			// colony has already found. (Toggle: "Discover all items in containers".)
			if (!Mod.Options.DiscoverAllUsableItems || s_discovered)
				return;
			s_discovered = true;

			try
			{
				// Specific usable items that aren't part of the standard solid filters.
				var ids = new List<string>
				{
					BasicFabricConfig.ID,
					WoodLogConfig.ID,
					SwampLilyFlowerConfig.ID,
					CrabShellConfig.ID,
					CrabWoodShellConfig.ID,
					GeneShufflerRechargeConfig.ID,
					HeatCubeConfig.ID,
					OrbitalResearchDatabankConfig.ID,
					GasGrassHarvestedConfig.ID,
					TableSaltConfig.ID,
					EggShellConfig.ID,
					RotPileConfig.ID,
				};
				foreach (var id in ids)
					DiscoverPrefab(id);

				// Every element (solid / liquid / gas).
				foreach (var element in ElementLoader.elements)
				{
					if (element.tag.ProperName().Contains("MISSING")) continue;
					DiscoveredResources.Instance.Discover(element.tag, element.GetMaterialCategoryTag());
				}

				// Every stockable prefab matching this storage's filters. This automatically
				// picks up new / DLC items in those categories, with no hardcoded list to maintain.
				var filters = storage != null ? storage.storageFilters : null;
				if (filters != null && filters.Count > 0)
				{
					foreach (var prefab in Assets.Prefabs)
					{
						if (prefab == null) continue;
						for (int i = 0; i < filters.Count; i++)
						{
							if (prefab.HasTag(filters[i]))
							{
								DiscoveredResources.Instance.Discover(prefab.PrefabTag, DiscoveredResources.GetCategoryForEntity(prefab));
								break;
							}
						}
					}
				}
			}
			catch (System.Exception e)
			{
				Debug.LogWarning("[FreeResourceBuildings] item discovery failed: " + e.Message);
			}
		}

		// Discover a single prefab by id, straight from the prefab (no throwaway instantiation).
		private static void DiscoverPrefab(string id)
		{
			try
			{
				var prefab = Assets.GetPrefab(id);
				if (prefab == null) return;
				var prefabId = prefab.GetComponent<KPrefabID>();
				if (prefabId == null) return;
				DiscoveredResources.Instance.Discover(prefabId.PrefabTag, DiscoveredResources.GetCategoryForEntity(prefabId));
			}
			catch
			{
				// Ignore items that can't be resolved in this game version / DLC combo.
			}
		}
	}
}
