using FreeResourceBuildingsPatches;
using STRINGS;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUNING;
using UnityEngine;

namespace FreeResourceBuildings
{
	public class FoodStorageGenerator : FreeStorage
	{
		// Discovery is global; run it once per session no matter how many fridges are placed.
		private static bool s_discovered;

		// Magic Refrigerator is a pure source, same as the Magic Storage: no deliveries.
		protected override bool AcceptDeliveries => false;

		protected override void OnSpawn()
		{
			base.OnSpawn();

			if (!Mod.Options.DiscoverAllUsableItems || s_discovered)
				return;
			s_discovered = true;

			try
			{
				foreach (EdiblesManager.FoodInfo food in EdiblesManager.GetAllFoodTypes())
				{
					try
					{
						var category = (double)food.CaloriesPerUnit == 0.0 ? GameTags.CookingIngredient : GameTags.Edible;
						DiscoveredResources.Instance.Discover(food.Id.ToTag(), category);
					}
					catch { }
				}

				// Clear the "NEW!" flood so it doesn't churn the UI all session (same fix as
				// StorageGenerator — see the note there).
				DiscoveredResources.Instance.newDiscoveries.Clear();
			}
			catch (System.Exception e)
			{
				Debug.LogWarning("[FreeResourceBuildings] food discovery failed: " + e.Message);
			}
		}

	}
}

