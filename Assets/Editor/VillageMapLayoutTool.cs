using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IsometricRPG.EditorTools
{
    public static class VillageMapLayoutTool
    {
        private const string BuildingsRoot = "Assets/Art/FBX/";
        private const string PropsRoot = "Assets/Art/FBX 1/";
        private const string GeneratedRootName = "VillageMap_Generated";
        private const int ObstacleLayer = 9;

        private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();
        private static readonly HashSet<string> LoggedPrefabs = new HashSet<string>();

        [MenuItem("Tools/Isometric RPG/Build & Polish Village Map (FBX)")]
        public static void BuildVillageMap()
        {
            PrefabCache.Clear();
            LoggedPrefabs.Clear();

            try
            {
                EditorUtility.DisplayProgressBar("Village Map Builder", "Preparing scene...", 0.05f);

                // 1. Disable legacy tiny/placeholder map groups safely (Undo-friendly)
                DisableLegacyObject("Map_Expansion");
                DisableLegacyObject("GroundAssets");
                DisableLegacyObject("Obstacles");

                // Remove previous generated root if re-running
                GameObject existing = GameObject.Find(GeneratedRootName);
                if (existing != null)
                {
                    Undo.DestroyObjectImmediate(existing);
                }

                GameObject root = new GameObject(GeneratedRootName);
                Undo.RegisterCreatedObjectUndo(root, "Build Village Map");

                Transform roads = CreateGroup(root.transform, "Roads");
                Transform buildings = CreateGroup(root.transform, "Buildings");
                Transform market = CreateGroup(root.transform, "Market");
                Transform farmAndCraft = CreateGroup(root.transform, "FarmAndCraft");
                Transform stealthCover = CreateGroup(root.transform, "StealthCover");
                Transform campAndProps = CreateGroup(root.transform, "CampAndProps");
                Transform perimeter = CreateGroup(root.transform, "Perimeter");
                Transform lighting = CreateGroup(root.transform, "Lighting");

                int placedCount = 0;

                // 2. Cobblestone Road Network (normalized to 3.6-unit tiles, no colliders)
                EditorUtility.DisplayProgressBar("Village Map Builder", "Laying cobblestone roads...", 0.18f);
                placedCount += BuildRoadNetwork(roads);

                // 3. Village Buildings (human-scale proportions relative to 2.0-unit characters)
                EditorUtility.DisplayProgressBar("Village Map Builder", "Placing village buildings...", 0.35f);
                placedCount += BuildBuildings(buildings);

                // 4. East Market District
                EditorUtility.DisplayProgressBar("Village Map Builder", "Decorating East Market...", 0.50f);
                placedCount += BuildEastMarket(market);

                // 5. West Farm, Stable, Sawmill & Blacksmith Craft Yard
                EditorUtility.DisplayProgressBar("Village Map Builder", "Decorating West Farm & Forge...", 0.62f);
                placedCount += BuildWestFarmAndForge(farmAndCraft);

                // 6. Central Courtyard & Tactical Stealth Cover (Layer 9 obstacles for A* & Vision)
                EditorUtility.DisplayProgressBar("Village Map Builder", "Placing stealth cover & courtyard...", 0.74f);
                placedCount += BuildCentralCourtyardAndCover(stealthCover);

                // 7. South Spawn Camp & North Square Props
                EditorUtility.DisplayProgressBar("Village Map Builder", "Decorating camps & squares...", 0.84f);
                placedCount += BuildCampsAndSquares(campAndProps);

                // 8. Perimeter Fences & Rocks
                EditorUtility.DisplayProgressBar("Village Map Builder", "Framing village perimeter...", 0.90f);
                placedCount += BuildPerimeter(perimeter);

                // 9. Properly-scaled Bonfire Light Sources + Warm Point Lights
                EditorUtility.DisplayProgressBar("Village Map Builder", "Setting up bonfires & lighting...", 0.96f);
                int bonfireCount = BuildBonfireLighting(lighting);

                Scene activeScene = SceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(activeScene);
                    EditorSceneManager.SaveScene(activeScene);
                }

                EditorUtility.ClearProgressBar();

                string msg =
                    $"Köy haritası düzenlendi ve ölçeklendirildi!\n\n" +
                    $"• Yerleştirilen FBX obje sayısı: {placedCount}\n" +
                    $"• Ölçeklendirilmiş ateş/ışık kaynağı (Bonfire + PointLight): {bonfireCount}\n" +
                    $"• Tüm binalar ve siper objeleri gerçek karakter boyuna (~2 birim) göre otomatik normalize edildi ve Layer 9 (Obstacle) collider eklendi.\n" +
                    $"• Eski küçük ölçekli Map_Expansion / GroundAssets / Obstacles grupları devre dışı bırakıldı (silinmedi).";

                Debug.Log("[VillageMapLayoutTool] " + msg);
                EditorUtility.DisplayDialog("Village Map Builder", msg, "Tamam");
            }
            catch (System.Exception ex)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogError($"[VillageMapLayoutTool] Failed: {ex}");
                EditorUtility.DisplayDialog("Village Map Builder Hatası", ex.Message, "Tamam");
            }
        }

        private static int BuildRoadNetwork(Transform parent)
        {
            int count = 0;
            const float tileSize = 3.8f;

            // Central Plaza & North Square cobblestone pads
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    count += SpawnRoadTile(parent, "Path_Square.fbx", new Vector3(x * tileSize, 0f, z * tileSize), 0f, tileSize);
                }
            }

            for (int x = -1; x <= 1; x++)
            {
                count += SpawnRoadTile(parent, "Path_Square.fbx", new Vector3(x * tileSize, 0f, 24f), 0f, tileSize);
                count += SpawnRoadTile(parent, "Path_Square.fbx", new Vector3(x * tileSize, 0f, 20.2f), 0f, tileSize);
            }

            // Main North-South Avenue (x = 0)
            for (float z = -26f; z <= 28f; z += tileSize)
            {
                if (z >= -4.5f && z <= 4.5f) continue;
                if (z >= 19f && z <= 25.5f) continue;
                count += SpawnRoadTile(parent, "Path_Straight.fbx", new Vector3(0f, 0f, z), 0f, tileSize);
            }

            // Main East-West Avenue (z = 4)
            for (float x = -25f; x <= 23f; x += tileSize)
            {
                if (x >= -4.5f && x <= 4.5f) continue;
                count += SpawnRoadTile(parent, "Path_Straight.fbx", new Vector3(x, 0f, 4f), 90f, tileSize);
            }

            // East Market Street (x = 20, z = -12..14)
            for (float z = -12f; z <= 14f; z += tileSize)
            {
                if (Mathf.Abs(z - 4f) < 2f) continue;
                count += SpawnRoadTile(parent, "Path_Straight.fbx", new Vector3(20f, 0f, z), 0f, tileSize);
            }

            // West Farm Road (x = -22, z = -10..16)
            for (float z = -10f; z <= 16f; z += tileSize)
            {
                if (Mathf.Abs(z - 4f) < 2f) continue;
                count += SpawnRoadTile(parent, "Path_Straight.fbx", new Vector3(-22f, 0f, z), 0f, tileSize);
            }

            // South Spawn Connector (from Player/Larry at x=10, z=-25 to main road)
            for (float x = 3.8f; x <= 11.4f; x += tileSize)
            {
                count += SpawnRoadTile(parent, "Path_Straight.fbx", new Vector3(x, 0f, -24.5f), 90f, tileSize);
            }

            return count;
        }

        private static int BuildBuildings(Transform parent)
        {
            int count = 0;

            // North focal landmark
            count += SpawnBuilding(parent, "Bell_Tower.fbx", "Bell_Tower_North", new Vector3(0f, 0f, 35.5f), 180f, 12.5f);

            // East district
            count += SpawnBuilding(parent, "Inn.fbx", "Inn_East", new Vector3(32.5f, 0f, -9f), -90f, 7.2f);
            count += SpawnBuilding(parent, "House_2.fbx", "House_NE", new Vector3(23f, 0f, 29f), 210f, 5.8f);
            count += SpawnBuilding(parent, "House_1.fbx", "House_EastNorth", new Vector3(33f, 0f, 18.5f), -90f, 5.6f);
            count += SpawnBuilding(parent, "House_3.fbx", "House_SE", new Vector3(26.5f, 0f, -24.5f), -45f, 5.8f);

            // West district
            count += SpawnBuilding(parent, "Stable.fbx", "Stable_West", new Vector3(-32.5f, 0f, 11f), 90f, 6.2f);
            count += SpawnBuilding(parent, "Sawmill.fbx", "Sawmill_West", new Vector3(-32.5f, 0f, -8.5f), 90f, 6.4f);
            count += SpawnBuilding(parent, "Mill.fbx", "Mill_SW", new Vector3(-31f, 0f, -25.5f), 45f, 11.5f);
            count += SpawnBuilding(parent, "Blacksmith.fbx", "Blacksmith_SW", new Vector3(-16.5f, 0f, -15.5f), 45f, 6.0f);
            count += SpawnBuilding(parent, "House_1.fbx", "House_NW", new Vector3(-23f, 0f, 29.5f), 145f, 5.8f);
            count += SpawnBuilding(parent, "House_3.fbx", "House_WestNorth", new Vector3(-33f, 0f, 23f), 110f, 5.5f);

            // South framing houses
            count += SpawnBuilding(parent, "House_4.fbx", "House_SouthWest", new Vector3(-10.5f, 0f, -29.5f), 20f, 5.8f);
            count += SpawnBuilding(parent, "House_2.fbx", "House_SouthEdge", new Vector3(1.5f, 0f, -34.5f), 0f, 5.6f);

            return count;
        }

        private static int BuildEastMarket(Transform parent)
        {
            int count = 0;

            // Row of market stalls along East Market street (Guard_EastMarket patrols x=20)
            count += SpawnProp(parent, "MarketStand_1.fbx", "MarketStand_1", new Vector3(26.2f, 0f, -1.5f), -90f, 3.2f, addCollider: true);
            count += SpawnProp(parent, "MarketStand_2.fbx", "MarketStand_2", new Vector3(26.2f, 0f, 3.2f), -90f, 3.2f, addCollider: true);
            count += SpawnProp(parent, "MarketStand_1.fbx", "MarketStand_3", new Vector3(26.2f, 0f, 8.8f), -90f, 3.2f, addCollider: true);
            count += SpawnProp(parent, "MarketStand_2.fbx", "MarketStand_4", new Vector3(26.2f, 0f, 13.4f), -90f, 3.2f, addCollider: true);

            // Goods, barrels, crates, packages, cart
            count += SpawnProp(parent, "Crate.fbx", "Market_Crate_1", new Vector3(24.0f, 0f, 1.0f), 15f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Market_Barrel_1", new Vector3(24.2f, 0f, 11.0f), 0f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Market_Barrel_2", new Vector3(25.2f, 0f, 11.6f), 40f, 1.2f, addCollider: true);
            count += SpawnProp(parent, "Bags.fbx", "Market_Bags_1", new Vector3(23.8f, 0f, 5.8f), 25f, 1.0f, addCollider: false);
            count += SpawnProp(parent, "Bag_Open.fbx", "Market_BagOpen_1", new Vector3(24.2f, 0f, 15.2f), -30f, 0.95f, addCollider: false);
            count += SpawnProp(parent, "Package_1.fbx", "Market_Package_1", new Vector3(29.2f, 0f, 5.5f), 12f, 1.1f, addCollider: true);
            count += SpawnProp(parent, "Package_2.fbx", "Market_Package_2", new Vector3(29.4f, 0f, 10.5f), -20f, 1.1f, addCollider: true);
            count += SpawnProp(parent, "Cart.fbx", "Market_Cart", new Vector3(15.5f, 0f, 9.5f), 25f, 2.2f, addCollider: true);
            count += SpawnProp(parent, "Bench_2.fbx", "Market_Bench", new Vector3(15.2f, 0f, -1.5f), 90f, 1.0f, addCollider: true);

            // Inn courtyard props
            count += SpawnProp(parent, "Stairs.fbx", "Inn_Stairs", new Vector3(27.2f, 0f, -9.0f), -90f, 1.6f, addCollider: false);
            count += SpawnProp(parent, "Barrel.fbx", "Inn_Barrel_1", new Vector3(26.8f, 0f, -5.2f), 0f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Inn_Barrel_2", new Vector3(27.9f, 0f, -4.6f), 50f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Bench_1.fbx", "Inn_Bench_1", new Vector3(25.8f, 0f, -12.8f), 0f, 1.0f, addCollider: true);

            return count;
        }

        private static int BuildWestFarmAndForge(Transform parent)
        {
            int count = 0;

            // Stable & farm props (Guard_WestFarm patrols x=-22)
            count += SpawnProp(parent, "Cart.fbx", "Farm_Cart_1", new Vector3(-26.8f, 0f, 1.5f), 15f, 2.3f, addCollider: true);
            count += SpawnProp(parent, "Hay.fbx", "Farm_Hay_1", new Vector3(-27.2f, 0f, 14.2f), 10f, 1.7f, addCollider: true);
            count += SpawnProp(parent, "Hay.fbx", "Farm_Hay_2", new Vector3(-29.2f, 0f, 16.0f), 45f, 1.55f, addCollider: true);
            count += SpawnProp(parent, "Hay.fbx", "Farm_Hay_3", new Vector3(-26.5f, 0f, 8.2f), -25f, 1.5f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Farm_Barrel_1", new Vector3(-26.2f, 0f, -3.5f), 0f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Crate.fbx", "Farm_Crate_1", new Vector3(-27.4f, 0f, -4.4f), 20f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Bags.fbx", "Farm_Bags_1", new Vector3(-26.5f, 0f, -15.5f), 30f, 1.05f, addCollider: false);
            count += SpawnProp(parent, "Cart.fbx", "Mill_Cart", new Vector3(-24.2f, 0f, -21.5f), -35f, 2.25f, addCollider: true);

            // Blacksmith forge yard props
            count += SpawnProp(parent, "Cauldron.fbx", "Forge_Cauldron", new Vector3(-12.5f, 0f, -11.8f), 0f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Forge_Barrel", new Vector3(-11.8f, 0f, -15.5f), 15f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Crate.fbx", "Forge_Crate", new Vector3(-14.2f, 0f, -19.5f), -10f, 1.25f, addCollider: true);

            return count;
        }

        private static int BuildCentralCourtyardAndCover(Transform parent)
        {
            int count = 0;

            // Central Plaza landmark (Well) - also serves as stealth cover!
            count += SpawnProp(parent, "Well.fbx", "Central_Well", new Vector3(-1.8f, 0f, 1.8f), 20f, 2.8f, addCollider: true);

            // West-center stealth cover cluster (replacing old Wall_CenterLeft at -5.5, 2)
            count += SpawnProp(parent, "Cart.fbx", "Cover_CenterWest_Cart", new Vector3(-5.8f, 0f, 1.6f), 10f, 2.2f, addCollider: true);
            count += SpawnProp(parent, "Crate.fbx", "Cover_CenterWest_Crate", new Vector3(-5.8f, 0f, 4.4f), 15f, 1.3f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Cover_CenterWest_Barrel", new Vector3(-4.5f, 0f, 4.6f), 0f, 1.25f, addCollider: true);

            // North-center stealth cover cluster (replacing old Wall_North at 1, 8.5 - clears Guard_North at z=12)
            count += SpawnProp(parent, "Fence.fbx", "Cover_North_Fence1", new Vector3(-1.5f, 0f, 8.4f), 0f, 1.45f, addCollider: true);
            count += SpawnProp(parent, "Fence.fbx", "Cover_North_Fence2", new Vector3(1.8f, 0f, 8.4f), 0f, 1.45f, addCollider: true);
            count += SpawnProp(parent, "Crate.fbx", "Cover_North_Crate", new Vector3(3.6f, 0f, 8.2f), 25f, 1.35f, addCollider: true);
            count += SpawnProp(parent, "Hay.fbx", "Cover_North_Hay", new Vector3(-3.4f, 0f, 8.2f), -15f, 1.55f, addCollider: true);

            // South-center stealth cover (near old Crate_South at -2, -6 - clears Guard_Center at (1.2,-5)..(5.8,-5))
            count += SpawnProp(parent, "Crate.fbx", "Cover_South_Crate1", new Vector3(-2.6f, 0f, -7.8f), 10f, 1.35f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Cover_South_Barrel1", new Vector3(-3.9f, 0f, -7.5f), 0f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Bags.fbx", "Cover_South_Bags", new Vector3(-1.4f, 0f, -8.2f), 40f, 1.0f, addCollider: false);

            // East-center stealth cover (replacing old Pillar_East at 11, 4)
            count += SpawnProp(parent, "Crate.fbx", "Cover_East_Crate1", new Vector3(10.8f, 0f, 1.2f), 12f, 1.4f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Cover_East_Barrel1", new Vector3(11.9f, 0f, 0.5f), 0f, 1.3f, addCollider: true);
            count += SpawnProp(parent, "Package_1.fbx", "Cover_East_Pkg", new Vector3(10.8f, 0f, 7.2f), -18f, 1.3f, addCollider: true);
            count += SpawnProp(parent, "Bench_1.fbx", "Cover_East_Bench", new Vector3(12.2f, 0f, 7.4f), 90f, 1.05f, addCollider: true);

            // West-mid stealth cover (between Guard_West at x=-10 and Guard_WestFarm at x=-22)
            count += SpawnProp(parent, "Rock_2.fbx", "Cover_WestMid_Rock", new Vector3(-15.5f, 0f, -1.5f), 30f, 2.1f, addCollider: true);
            count += SpawnProp(parent, "Hay.fbx", "Cover_WestMid_Hay", new Vector3(-15.5f, 0f, 9.5f), 15f, 1.65f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "Cover_WestMid_Barrel", new Vector3(-14.2f, 0f, 10.2f), 0f, 1.25f, addCollider: true);

            // Mid-north tactical cover (between z=12 and z=24)
            count += SpawnProp(parent, "Bench_2.fbx", "MidNorth_Bench_W", new Vector3(-7.5f, 0f, 17.5f), 0f, 1.05f, addCollider: true);
            count += SpawnProp(parent, "Crate.fbx", "MidNorth_Crate_E", new Vector3(8.5f, 0f, 17.5f), 20f, 1.35f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "MidNorth_Barrel_E", new Vector3(9.8f, 0f, 17.2f), 0f, 1.25f, addCollider: true);

            return count;
        }

        private static int BuildCampsAndSquares(Transform parent)
        {
            int count = 0;

            // North Square (around Bell Tower, clearing Guard_NorthSquare at z=24)
            count += SpawnProp(parent, "Gazebo.fbx", "North_Gazebo", new Vector3(-13.5f, 0f, 28.5f), 15f, 4.6f, addCollider: true);
            count += SpawnProp(parent, "Well.fbx", "North_Well", new Vector3(12.5f, 0f, 27.5f), -30f, 2.8f, addCollider: true);
            count += SpawnProp(parent, "Bench_1.fbx", "North_Bench_1", new Vector3(-4.2f, 0f, 28.5f), 90f, 1.05f, addCollider: true);
            count += SpawnProp(parent, "Bench_1.fbx", "North_Bench_2", new Vector3(4.2f, 0f, 28.5f), -90f, 1.05f, addCollider: true);

            // South Camp (right next to Player spawn (10.27,-24.65) and Larry (10.12,-28.27))
            count += SpawnProp(parent, "Cauldron.fbx", "SouthCamp_Cauldron", new Vector3(4.8f, 0f, -22.5f), 0f, 1.2f, addCollider: true);
            count += SpawnProp(parent, "Bench_1.fbx", "SouthCamp_Bench_1", new Vector3(3.0f, 0f, -27.2f), 0f, 1.05f, addCollider: true);
            count += SpawnProp(parent, "Bench_2.fbx", "SouthCamp_Bench_2", new Vector3(-0.2f, 0f, -24.0f), 90f, 1.05f, addCollider: true);
            count += SpawnProp(parent, "Crate.fbx", "SouthCamp_Crate_1", new Vector3(-2.5f, 0f, -21.2f), 18f, 1.3f, addCollider: true);
            count += SpawnProp(parent, "Barrel.fbx", "SouthCamp_Barrel_1", new Vector3(-3.8f, 0f, -21.8f), 0f, 1.25f, addCollider: true);
            count += SpawnProp(parent, "Bags.fbx", "SouthCamp_Bags", new Vector3(5.6f, 0f, -26.4f), -25f, 1.0f, addCollider: false);
            count += SpawnProp(parent, "Bag_Open.fbx", "SouthCamp_BagOpen", new Vector3(6.6f, 0f, -27.2f), 40f, 0.95f, addCollider: false);
            count += SpawnProp(parent, "Package_2.fbx", "SouthCamp_Package", new Vector3(14.5f, 0f, -27.5f), 15f, 1.15f, addCollider: true);
            count += SpawnProp(parent, "Cart.fbx", "SouthEast_Cart", new Vector3(17.5f, 0f, -25.0f), -20f, 2.25f, addCollider: true);

            return count;
        }

        private static int BuildPerimeter(Transform parent)
        {
            int count = 0;

            // North fence border
            for (float x = -34f; x <= 34f; x += 4.2f)
            {
                if (x > -6f && x < 6f) continue; // Behind Bell Tower
                count += SpawnProp(parent, "Fence.fbx", $"Fence_N_{x:0}", new Vector3(x, 0f, 38.5f), 0f, 1.55f, addCollider: true);
            }

            // South fence border
            for (float x = -34f; x <= 34f; x += 4.2f)
            {
                if (x > -4f && x < 14f) continue; // South entrance & House_SouthEdge
                count += SpawnProp(parent, "Fence.fbx", $"Fence_S_{x:0}", new Vector3(x, 0f, -37.5f), 0f, 1.55f, addCollider: true);
            }

            // West fence border
            for (float z = -32f; z <= 34f; z += 4.2f)
            {
                count += SpawnProp(parent, "Fence.fbx", $"Fence_W_{z:0}", new Vector3(-39.5f, 0f, z), 90f, 1.55f, addCollider: true);
            }

            // East fence border
            for (float z = -32f; z <= 34f; z += 4.2f)
            {
                count += SpawnProp(parent, "Fence.fbx", $"Fence_E_{z:0}", new Vector3(39.5f, 0f, z), 90f, 1.55f, addCollider: true);
            }

            // Natural rock outcrops framing corners & borders
            count += SpawnProp(parent, "Rock_1.fbx", "Rock_NW_1", new Vector3(-36.5f, 0f, 35.5f), 20f, 3.0f, addCollider: true);
            count += SpawnProp(parent, "Rock_2.fbx", "Rock_NW_2", new Vector3(-33.5f, 0f, 36.2f), 75f, 2.1f, addCollider: true);
            count += SpawnProp(parent, "Rock_3.fbx", "Rock_NE_1", new Vector3(35.5f, 0f, 34.5f), -35f, 3.2f, addCollider: true);
            count += SpawnProp(parent, "Rock_1.fbx", "Rock_NE_2", new Vector3(36.5f, 0f, 29.5f), 50f, 2.2f, addCollider: true);
            count += SpawnProp(parent, "Rock_2.fbx", "Rock_SE_1", new Vector3(35.5f, 0f, -33.5f), 15f, 2.9f, addCollider: true);
            count += SpawnProp(parent, "Rock_3.fbx", "Rock_SW_1", new Vector3(-36.0f, 0f, -34.0f), -45f, 3.1f, addCollider: true);
            count += SpawnProp(parent, "Rock_1.fbx", "Rock_EastMid", new Vector3(35.5f, 0f, 4.5f), 85f, 2.3f, addCollider: true);
            count += SpawnProp(parent, "Rock_2.fbx", "Rock_SouthMid", new Vector3(16.5f, 0f, -34.5f), 40f, 2.4f, addCollider: true);

            return count;
        }

        private static int BuildBonfireLighting(Transform parent)
        {
            // Properly sized Bonfire_Lit models paired with warm flickering Point Lights
            var spots = new (string name, Vector3 pos, float height, float intensity, float range)[]
            {
                ("Bonfire_SouthCamp",     new Vector3(3.0f, 0f, -24.2f),  1.75f, 20f, 22f),
                ("Bonfire_CentralPlaza",  new Vector3(2.0f, 0f, 1.8f),    1.85f, 22f, 24f),
                ("Bonfire_NorthSquare",   new Vector3(0.0f, 0f, 28.5f),   1.85f, 22f, 24f),
                ("Bonfire_EastMarket",    new Vector3(23.6f, 0f, 6.2f),   1.70f, 19f, 21f),
                ("Bonfire_InnCourtyard",  new Vector3(25.2f, 0f, -9.0f),  1.70f, 19f, 20f),
                ("Bonfire_WestFarm",      new Vector3(-25.8f, 0f, 5.2f),  1.75f, 20f, 22f),
                ("Bonfire_Blacksmith",    new Vector3(-12.2f, 0f, -13.8f),1.70f, 19f, 20f),
                ("Bonfire_SouthEastRoad", new Vector3(15.2f, 0f, -18.0f), 1.65f, 18f, 20f),
            };

            int count = 0;
            foreach (var spot in spots)
            {
                GameObject bonfire = SpawnNormalized(
                    PropsRoot + "Bonfire_Lit.fbx",
                    spot.name,
                    parent,
                    spot.pos,
                    Random.Range(0f, 360f),
                    targetHeight: spot.height,
                    targetFootprintXZ: 0f,
                    yOffset: 0f,
                    addObstacleCollider: true,
                    colliderInset: 0.15f);

                if (bonfire == null) continue;

                GameObject lightObj = new GameObject(spot.name + "_Light");
                lightObj.transform.SetParent(parent, false);
                lightObj.transform.position = spot.pos + new Vector3(0f, spot.height * 1.05f, 0f);

                Light light = lightObj.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.58f, 0.18f, 1f);
                light.intensity = spot.intensity;
                light.range = spot.range;
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.75f;

                BonfireLightFlicker flicker = lightObj.AddComponent<BonfireLightFlicker>();
                flicker.Configure(spot.intensity, amount: 2.2f, speed: 6.0f);

                count++;
            }

            return count;
        }

        private static int SpawnRoadTile(Transform parent, string fileName, Vector3 pos, float yRot, float targetFootprint)
        {
            GameObject go = SpawnNormalized(
                PropsRoot + fileName,
                fileName.Replace(".fbx", ""),
                parent,
                pos,
                yRot,
                targetHeight: 0f,
                targetFootprintXZ: targetFootprint,
                yOffset: 0.02f,
                addObstacleCollider: false,
                colliderInset: 0f);
            return go != null ? 1 : 0;
        }

        private static int SpawnBuilding(Transform parent, string fileName, string instanceName, Vector3 pos, float yRot, float targetHeight)
        {
            GameObject go = SpawnNormalized(
                BuildingsRoot + fileName,
                instanceName,
                parent,
                pos,
                yRot,
                targetHeight: targetHeight,
                targetFootprintXZ: 0f,
                yOffset: 0f,
                addObstacleCollider: true,
                colliderInset: 0.35f);
            return go != null ? 1 : 0;
        }

        private static int SpawnProp(Transform parent, string fileName, string instanceName, Vector3 pos, float yRot, float targetHeight, bool addCollider)
        {
            GameObject go = SpawnNormalized(
                PropsRoot + fileName,
                instanceName,
                parent,
                pos,
                yRot,
                targetHeight: targetHeight,
                targetFootprintXZ: 0f,
                yOffset: 0f,
                addObstacleCollider: addCollider,
                colliderInset: 0.12f);
            return go != null ? 1 : 0;
        }

        private static GameObject SpawnNormalized(
            string assetPath,
            string instanceName,
            Transform parent,
            Vector3 worldPos,
            float yRotation,
            float targetHeight,
            float targetFootprintXZ,
            float yOffset,
            bool addObstacleCollider,
            float colliderInset)
        {
            GameObject prefab = LoadPrefab(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[VillageMapLayoutTool] Missing FBX asset: {assetPath}");
                return null;
            }

            // Use a clean wrapper parent so we NEVER overwrite the FBX's native Blender
            // root rotation (e.g. -90 deg on X) or native root scale (e.g. 100).
            GameObject wrapper = new GameObject(instanceName);
            wrapper.transform.SetParent(parent, false);
            wrapper.transform.position = Vector3.zero;
            wrapper.transform.rotation = Quaternion.identity;
            wrapper.transform.localScale = Vector3.one;

            GameObject model = PrefabUtility.InstantiatePrefab(prefab, wrapper.transform) as GameObject;
            if (model == null)
            {
                Object.DestroyImmediate(wrapper);
                return null;
            }

            // Measure true upright bounds while wrapper is at origin / identity / scale=1
            if (!TryGetCombinedBounds(wrapper, out Bounds rawBounds))
            {
                Object.DestroyImmediate(wrapper);
                return null;
            }

            // Re-center model inside wrapper so wrapper origin is at the exact bottom-center
            Vector3 recenterOffset = new Vector3(-rawBounds.center.x, -rawBounds.min.y, -rawBounds.center.z);
            model.transform.position += recenterOffset;

            float scaleFactor = 1f;
            if (targetHeight > 0f && rawBounds.size.y > 0.001f)
            {
                scaleFactor = targetHeight / rawBounds.size.y;
            }
            else if (targetFootprintXZ > 0f)
            {
                float maxXZ = Mathf.Max(rawBounds.size.x, rawBounds.size.z);
                if (maxXZ > 0.001f)
                {
                    scaleFactor = targetFootprintXZ / maxXZ;
                }
            }

            wrapper.transform.localScale = Vector3.one * scaleFactor;

            if (LoggedPrefabs.Add(assetPath))
            {
                Debug.Log($"[VillageMapLayoutTool] {assetPath} rawSize={rawBounds.size} -> scaleFactor={scaleFactor:F3} finalSize={rawBounds.size * scaleFactor}");
            }

            // Fit snug upright BoxCollider on wrapper (Layer 9) BEFORE rotating wrapper
            if (addObstacleCollider)
            {
                SetLayerRecursively(wrapper, ObstacleLayer);

                BoxCollider box = wrapper.AddComponent<BoxCollider>();
                float safeScale = Mathf.Max(0.0001f, scaleFactor);
                float sx = Mathf.Max(0.35f, rawBounds.size.x * safeScale - colliderInset * 2f) / safeScale;
                float sy = Mathf.Max(0.5f, rawBounds.size.y * safeScale) / safeScale;
                float sz = Mathf.Max(0.35f, rawBounds.size.z * safeScale - colliderInset * 2f) / safeScale;

                box.center = new Vector3(0f, rawBounds.size.y * 0.5f, 0f);
                box.size = new Vector3(sx, sy, sz);
            }

            // Place wrapper at final ground position and Y rotation
            wrapper.transform.position = new Vector3(worldPos.x, yOffset, worldPos.z);
            wrapper.transform.rotation = Quaternion.Euler(0f, yRotation, 0f);

            return wrapper;
        }

        private static GameObject LoadPrefab(string assetPath)
        {
            if (PrefabCache.TryGetValue(assetPath, out GameObject cached))
            {
                return cached;
            }

            GameObject loaded = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            PrefabCache[assetPath] = loaded;
            return loaded;
        }

        private static bool TryGetCombinedBounds(GameObject go, out Bounds bounds)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(includeInactive: true);
            if (renderers == null || renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return true;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            Transform tf = go.transform;
            for (int i = 0; i < tf.childCount; i++)
            {
                SetLayerRecursively(tf.GetChild(i).gameObject, layer);
            }
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            return obj.transform;
        }

        private static void DisableLegacyObject(string objectName)
        {
            GameObject legacy = GameObject.Find(objectName);
            if (legacy != null && legacy.activeSelf)
            {
                Undo.RecordObject(legacy, "Disable Legacy " + objectName);
                legacy.SetActive(false);
            }
        }
    }
}
