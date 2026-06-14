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

		// Magic Storage is a pure source: dupes never deliver into it (off-filter contents
		// get deleted, so deliveries would destroy resources).
		protected override bool AcceptDeliveries => false;

		protected override void OnSpawn()
		{
			base.OnSpawn();

			// When OFF, nothing is auto-populated: containers only show resources the
			// colony has already found. (Toggle: "Discover all items in containers".)
			if (!Mod.Options.DiscoverAllUsableItems || s_discovered)
				return;
			s_discovered = true;

			// Discovering everything at once on spawn froze the game (~0.4s) and flooded the
			// UI/notification queue. Spread it across frames instead. Runs once per session.
			StartCoroutine(DiscoverUsableItemsOverFrames());
		}

		private System.Collections.IEnumerator DiscoverUsableItemsOverFrames()
		{
			const int PerFrame = 12;
			int sinceYield = 0;

			// Every element (solid / liquid / gas) so any material can be selected even if
			// the colony hasn't found it yet.
			var elements = ElementLoader.elements;
			for (int i = 0; i < elements.Count; i++)
			{
				var element = elements[i];
				try
				{
					if (!element.tag.ProperName().Contains("MISSING"))
						DiscoveredResources.Instance.Discover(element.tag, element.GetMaterialCategoryTag());
				}
				catch { }
				if (++sinceYield >= PerFrame) { sinceYield = 0; yield return null; }
			}

			// Specific usable items that aren't simple elements. (No full prefab sweep:
			// it cost ~0.24s and wrongly discovered world features like geysers/comets.)
			string[] ids =
			{
				BasicFabricConfig.ID, WoodLogConfig.ID, SwampLilyFlowerConfig.ID,
				CrabShellConfig.ID, CrabWoodShellConfig.ID, GeneShufflerRechargeConfig.ID,
				HeatCubeConfig.ID, OrbitalResearchDatabankConfig.ID, GasGrassHarvestedConfig.ID,
				TableSaltConfig.ID, EggShellConfig.ID, RotPileConfig.ID,
			};
			foreach (var id in ids)
			{
				DiscoverPrefab(id);
				if (++sinceYield >= PerFrame) { sinceYield = 0; yield return null; }
			}

			// Bulk-discovering floods DiscoveredResources.newDiscoveries (the "NEW!" badge
			// tracking), which the game keeps processing for the rest of the session -> the
			// periodic stutter. That dict isn't saved, so reloading the save cleared it (and
			// fixed the stutter). Replicate that by clearing it now. The resources stay in
			// Discovered, so they still appear in container filters.
			try { DiscoveredResources.Instance.newDiscoveries.Clear(); } catch { }

			Debug.Log("[FreeResourceBuildings] item discovery complete (deferred, NEW! flags cleared).");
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
