using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IsometricRPG.AI;
using IsometricRPG.Combat;
using IsometricRPG.Dialogue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IsometricRPG.EditorTools
{
    public static class IsometricSpriteSetupTool
    {
        private const string GeneratedFolder = "Assets/Art/Animations/Generated";
        private const string PlayerSpriteSetPath = GeneratedFolder + "/Player_Ichtian_SpriteSet.asset";
        private const string EnemySpriteSetPath = GeneratedFolder + "/Enemy_Guard_SpriteSet.asset";
        private const string LarrySpriteSetPath = GeneratedFolder + "/Larry_Companion_SpriteSet.asset";

        private const string PlayerFramesRoot = "Assets/Art/Animations/Ichtian_Only/Frames_256x256";
        private const string EnemyFramesRoot = "Assets/Art/Animations/Frames_Separated_FullColor/256x256";
        private const string LarryFramesRoot = "Assets/Art/Animations/Ichtian + Sword_1 + Shadows/Frames_256x256";

        private static readonly string[] DirectionFolders =
        {
            "000", "022", "045", "067", "090", "112", "135", "157",
            "180", "202", "225", "247", "270", "292", "315", "337"
        };

        private struct ClipSpec
        {
            public string folderName;
            public float fps;
            public bool loop;
            public bool includeShadow;
        }

        [MenuItem("Tools/Isometric RPG/Setup Larry NPC Sprite Animations")]
        public static void SetupLarryOnly()
        {
            try
            {
                EnsureFolder(GeneratedFolder);

                ClipSpec[] larrySpecs = GetLarryClipSpecs();
                List<string> larryPngs = new List<string>();
                CollectPngPaths(LarryFramesRoot, larrySpecs, larryPngs);

                int reimported = EnsureImportedAsSprites(larryPngs);

                EditorUtility.DisplayProgressBar("Larry Sprite Setup", "Building Larry SpriteSet...", 0.85f);
                IsometricSpriteSet larrySet = LoadOrCreateSpriteSet(LarrySpriteSetPath);
                larrySet.idle = BuildClip(LarryFramesRoot, larrySpecs[0]);
                larrySet.walk = BuildClip(LarryFramesRoot, larrySpecs[1]);
                larrySet.run = BuildClip(LarryFramesRoot, larrySpecs[2]);
                larrySet.attack = BuildClip(LarryFramesRoot, larrySpecs[3]);
                larrySet.hit = BuildClip(LarryFramesRoot, larrySpecs[4]);
                larrySet.death = BuildClip(LarryFramesRoot, larrySpecs[5]);
                EditorUtility.SetDirty(larrySet);

                AssetDatabase.SaveAssets();

                EditorUtility.DisplayProgressBar("Larry Sprite Setup", "Configuring Larry_NPC in scene...", 0.95f);
                int configuredLarry = ApplyToLarryInScene(larrySet);

                Scene activeScene = SceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(activeScene);
                    EditorSceneManager.SaveScene(activeScene);
                }

                EditorUtility.ClearProgressBar();

                string summary =
                    $"Larry animasyon kurulumu tamamlandı!\n\n" +
                    $"• Sprite olarak ayarlanan görsel: {reimported} (toplam {larryPngs.Count})\n" +
                    $"• Larry (Ichtian + Sword_1 + Shadows 256x256): {configuredLarry} NPC güncellendi\n" +
                    $"• Asset: {LarrySpriteSetPath}";

                Debug.Log("[IsometricSpriteSetupTool] " + summary);
                EditorUtility.DisplayDialog("Larry Sprite Setup", summary, "Tamam");
            }
            catch (Exception ex)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogError($"[IsometricSpriteSetupTool] Larry setup failed: {ex}");
                EditorUtility.DisplayDialog("Larry Sprite Setup Hatası", ex.Message, "Tamam");
            }
        }

        private static ClipSpec[] GetLarryClipSpecs()
        {
            return new[]
            {
                new ClipSpec { folderName = "Idle_BattlePose", fps = 10f, loop = true, includeShadow = true },
                new ClipSpec { folderName = "Walk_Forward", fps = 14f, loop = true, includeShadow = true },
                new ClipSpec { folderName = "Run_Forward", fps = 18f, loop = true, includeShadow = true },
                new ClipSpec { folderName = "Attack_01", fps = 22f, loop = false, includeShadow = true },
                new ClipSpec { folderName = "Hit_Stomach", fps = 20f, loop = false, includeShadow = true },
                new ClipSpec { folderName = "Death_FallBack", fps = 18f, loop = false, includeShadow = true }
            };
        }

        [MenuItem("Tools/Isometric RPG/Setup Player & Enemy Sprite Animations")]
        public static void SetupAll()
        {
            try
            {
                EnsureFolder(GeneratedFolder);

                ClipSpec[] enemySpecs =
                {
                    new ClipSpec { folderName = "Idle", fps = 16f, loop = true, includeShadow = true },
                    new ClipSpec { folderName = "Walk", fps = 16f, loop = true, includeShadow = true },
                    new ClipSpec { folderName = "Run", fps = 24f, loop = true, includeShadow = true },
                    new ClipSpec { folderName = "Attack1", fps = 28f, loop = false, includeShadow = true },
                    new ClipSpec { folderName = "Hit", fps = 24f, loop = false, includeShadow = true },
                    new ClipSpec { folderName = "Death", fps = 20f, loop = false, includeShadow = true }
                };

                ClipSpec[] playerSpecs =
                {
                    new ClipSpec { folderName = "Idle_BattlePose", fps = 10f, loop = true, includeShadow = false },
                    new ClipSpec { folderName = "Walk_Forward", fps = 14f, loop = true, includeShadow = false },
                    new ClipSpec { folderName = "Run_Forward", fps = 18f, loop = true, includeShadow = false },
                    new ClipSpec { folderName = "Attack_01", fps = 22f, loop = false, includeShadow = false },
                    new ClipSpec { folderName = "Hit_Stomach", fps = 20f, loop = false, includeShadow = false },
                    new ClipSpec { folderName = "Death_FallBack", fps = 18f, loop = false, includeShadow = false }
                };

                // 1. Collect all PNG paths needed and ensure they are imported as Single Sprites
                List<string> allPngAssetPaths = new List<string>();
                CollectPngPaths(EnemyFramesRoot, enemySpecs, allPngAssetPaths);
                CollectPngPaths(PlayerFramesRoot, playerSpecs, allPngAssetPaths);

                int reimportedCount = EnsureImportedAsSprites(allPngAssetPaths);

                // 2. Build or update Enemy SpriteSet
                EditorUtility.DisplayProgressBar("Isometric Sprite Setup", "Building Enemy SpriteSet...", 0.75f);
                IsometricSpriteSet enemySet = LoadOrCreateSpriteSet(EnemySpriteSetPath);
                enemySet.idle = BuildClip(EnemyFramesRoot, enemySpecs[0]);
                enemySet.walk = BuildClip(EnemyFramesRoot, enemySpecs[1]);
                enemySet.run = BuildClip(EnemyFramesRoot, enemySpecs[2]);
                enemySet.attack = BuildClip(EnemyFramesRoot, enemySpecs[3]);
                enemySet.hit = BuildClip(EnemyFramesRoot, enemySpecs[4]);
                enemySet.death = BuildClip(EnemyFramesRoot, enemySpecs[5]);
                EditorUtility.SetDirty(enemySet);

                // 3. Build or update Player SpriteSet
                EditorUtility.DisplayProgressBar("Isometric Sprite Setup", "Building Player SpriteSet...", 0.85f);
                IsometricSpriteSet playerSet = LoadOrCreateSpriteSet(PlayerSpriteSetPath);
                playerSet.idle = BuildClip(PlayerFramesRoot, playerSpecs[0]);
                playerSet.walk = BuildClip(PlayerFramesRoot, playerSpecs[1]);
                playerSet.run = BuildClip(PlayerFramesRoot, playerSpecs[2]);
                playerSet.attack = BuildClip(PlayerFramesRoot, playerSpecs[3]);
                playerSet.hit = BuildClip(PlayerFramesRoot, playerSpecs[4]);
                playerSet.death = BuildClip(PlayerFramesRoot, playerSpecs[5]);
                EditorUtility.SetDirty(playerSet);

                AssetDatabase.SaveAssets();

                // 4. Apply to Player, Enemies, and Larry in the currently open scene
                EditorUtility.DisplayProgressBar("Isometric Sprite Setup", "Configuring Player & Enemies in scene...", 0.92f);
                int configuredPlayers = ApplyToPlayerInScene(playerSet);
                int configuredEnemies = ApplyToEnemiesInScene(enemySet);

                // Also configure Larry if his SpriteSet already exists
                IsometricSpriteSet existingLarrySet = AssetDatabase.LoadAssetAtPath<IsometricSpriteSet>(LarrySpriteSetPath);
                if (existingLarrySet != null)
                {
                    ApplyToLarryInScene(existingLarrySet);
                }

                Scene activeScene = SceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(activeScene);
                    EditorSceneManager.SaveScene(activeScene);
                }

                EditorUtility.ClearProgressBar();

                string summary =
                    $"Kurulum tamamlandı!\n\n" +
                    $"• Sprite olarak ayarlanan görsel: {reimportedCount} (toplam {allPngAssetPaths.Count})\n" +
                    $"• Player (Ichtian_Only 256x256): {configuredPlayers} karakter güncellendi\n" +
                    $"• Düşmanlar (Frames_Separated_FullColor 256x256 + Attack1): {configuredEnemies} düşman güncellendi\n\n" +
                    $"Oluşturulan assetler:\n- {PlayerSpriteSetPath}\n- {EnemySpriteSetPath}";

                Debug.Log("[IsometricSpriteSetupTool] " + summary);
                EditorUtility.DisplayDialog("Isometric Sprite Setup", summary, "Tamam");
            }
            catch (Exception ex)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogError($"[IsometricSpriteSetupTool] Setup failed: {ex}");
                EditorUtility.DisplayDialog("Isometric Sprite Setup Hatası", ex.Message, "Tamam");
            }
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static void CollectPngPaths(string rootAssetPath, ClipSpec[] specs, List<string> results)
        {
            foreach (ClipSpec spec in specs)
            {
                CollectLayerPngPaths($"{rootAssetPath}/{spec.folderName}/Body", results);
                if (spec.includeShadow)
                {
                    CollectLayerPngPaths($"{rootAssetPath}/{spec.folderName}/Shadow", results);
                }
            }
        }

        private static void CollectLayerPngPaths(string layerAssetPath, List<string> results)
        {
            foreach (string dir in DirectionFolders)
            {
                string dirAssetPath = $"{layerAssetPath}/{dir}";
                if (!Directory.Exists(dirAssetPath)) continue;

                string[] files = Directory.GetFiles(dirAssetPath, "*.png", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    results.Add(files[i].Replace('\\', '/'));
                }
            }
        }

        private static int EnsureImportedAsSprites(List<string> assetPaths)
        {
            List<string> toReimport = new List<string>();

            for (int i = 0; i < assetPaths.Count; i++)
            {
                if (i % 200 == 0)
                {
                    EditorUtility.DisplayProgressBar(
                        "Isometric Sprite Setup",
                        $"Checking texture import settings ({i}/{assetPaths.Count})...",
                        (float)i / Mathf.Max(1, assetPaths.Count) * 0.25f);
                }

                TextureImporter importer = AssetImporter.GetAtPath(assetPaths[i]) as TextureImporter;
                if (importer == null) continue;

                bool needsChange =
                    importer.textureType != TextureImporterType.Sprite ||
                    importer.spriteImportMode != SpriteImportMode.Single ||
                    !importer.alphaIsTransparency ||
                    importer.mipmapEnabled ||
                    Mathf.Abs(importer.spritePixelsToUnits - 100f) > 0.01f;

                if (needsChange)
                {
                    toReimport.Add(assetPaths[i]);
                }
            }

            if (toReimport.Count == 0) return 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < toReimport.Count; i++)
                {
                    if (i % 50 == 0)
                    {
                        EditorUtility.DisplayProgressBar(
                            "Isometric Sprite Setup",
                            $"Converting PNGs to Sprites ({i}/{toReimport.Count})...",
                            0.25f + (float)i / Mathf.Max(1, toReimport.Count) * 0.45f);
                    }

                    TextureImporter importer = AssetImporter.GetAtPath(toReimport[i]) as TextureImporter;
                    if (importer == null) continue;

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsToUnits = 100f;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh();
            return toReimport.Count;
        }

        private static IsometricSpriteSet LoadOrCreateSpriteSet(string assetPath)
        {
            IsometricSpriteSet existing = AssetDatabase.LoadAssetAtPath<IsometricSpriteSet>(assetPath);
            if (existing != null) return existing;

            IsometricSpriteSet created = ScriptableObject.CreateInstance<IsometricSpriteSet>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static IsometricSpriteClip BuildClip(string rootAssetPath, ClipSpec spec)
        {
            IsometricSpriteClip clip = new IsometricSpriteClip
            {
                clipName = spec.folderName,
                framesPerSecond = spec.fps,
                loop = spec.loop,
                directions = new DirectionalSpriteFrames[DirectionFolders.Length]
            };

            for (int d = 0; d < DirectionFolders.Length; d++)
            {
                string dirName = DirectionFolders[d];
                Sprite[] bodySprites = LoadSpritesFromFolder($"{rootAssetPath}/{spec.folderName}/Body/{dirName}");
                Sprite[] shadowSprites = spec.includeShadow
                    ? LoadSpritesFromFolder($"{rootAssetPath}/{spec.folderName}/Shadow/{dirName}")
                    : Array.Empty<Sprite>();

                clip.directions[d] = new DirectionalSpriteFrames
                {
                    angleDegrees = IsometricSpriteSet.DirectionAngles[d],
                    bodyFrames = bodySprites,
                    shadowFrames = shadowSprites
                };
            }

            return clip;
        }

        private static Sprite[] LoadSpritesFromFolder(string folderAssetPath)
        {
            if (!Directory.Exists(folderAssetPath))
            {
                return Array.Empty<Sprite>();
            }

            string[] files = Directory.GetFiles(folderAssetPath, "*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            List<Sprite> sprites = new List<Sprite>(files.Length);
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                {
                    sprites.Add(sprite);
                }
            }

            return sprites.ToArray();
        }

        private static int ApplyToPlayerInScene(IsometricSpriteSet playerSet)
        {
            PlayerCombatAndStealth player = UnityEngine.Object.FindAnyObjectByType<PlayerCombatAndStealth>();
            if (player == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj == null) return 0;
                ConfigureCharacterObject(playerObj, playerSet, visualScale: 2.1f, localOffset: new Vector3(0f, 0.12f, 0f), hideVisor: false);
                return 1;
            }

            ConfigureCharacterObject(player.gameObject, playerSet, visualScale: 2.1f, localOffset: new Vector3(0f, 0.12f, 0f), hideVisor: false);
            return 1;
        }

        private static int ApplyToEnemiesInScene(IsometricSpriteSet enemySet)
        {
            EnemyStealthAI[] enemies = UnityEngine.Object.FindObjectsByType<EnemyStealthAI>(FindObjectsSortMode.None);
            int count = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] == null) continue;
                ConfigureCharacterObject(enemies[i].gameObject, enemySet, visualScale: 2.15f, localOffset: new Vector3(0f, 0.12f, 0f), hideVisor: true);
                count++;
            }
            return count;
        }

        private static int ApplyToLarryInScene(IsometricSpriteSet larrySet)
        {
            LarryNPC larry = UnityEngine.Object.FindAnyObjectByType<LarryNPC>();
            if (larry == null) return 0;

            ConfigureCharacterObject(larry.gameObject, larrySet, visualScale: 2.1f, localOffset: new Vector3(0f, 0.12f, 0f), hideVisor: false);

            if (larry.GetComponent<LarryCompanionAI>() == null)
            {
                Undo.AddComponent<LarryCompanionAI>(larry.gameObject);
            }

            return 1;
        }

        private static void ConfigureCharacterObject(
            GameObject target,
            IsometricSpriteSet spriteSet,
            float visualScale,
            Vector3 localOffset,
            bool hideVisor)
        {
            Undo.RecordObject(target, "Configure Isometric Sprite Character");

            // Hide placeholder 3D capsule mesh renderer while keeping collider intact
            MeshRenderer rootMesh = target.GetComponent<MeshRenderer>();
            if (rootMesh != null)
            {
                Undo.RecordObject(rootMesh, "Hide Placeholder MeshRenderer");
                rootMesh.enabled = false;
            }

            if (hideVisor)
            {
                Transform visor = target.transform.Find("Visor");
                if (visor != null)
                {
                    MeshRenderer visorRenderer = visor.GetComponent<MeshRenderer>();
                    if (visorRenderer != null)
                    {
                        Undo.RecordObject(visorRenderer, "Hide Placeholder Visor");
                        visorRenderer.enabled = false;
                    }
                }
            }

            // Ensure visual hierarchy
            Transform visualRoot = target.transform.Find("SpriteVisual");
            if (visualRoot == null)
            {
                GameObject rootObj = new GameObject("SpriteVisual");
                Undo.RegisterCreatedObjectUndo(rootObj, "Create SpriteVisual");
                rootObj.transform.SetParent(target.transform, false);
                visualRoot = rootObj.transform;
            }

            SpriteRenderer bodyRenderer = EnsureSpriteChild(visualRoot, "Body");
            SpriteRenderer shadowRenderer = EnsureSpriteChild(visualRoot, "Shadow");

            IsometricSpriteAnimator spriteAnimator = target.GetComponent<IsometricSpriteAnimator>();
            if (spriteAnimator == null)
            {
                spriteAnimator = Undo.AddComponent<IsometricSpriteAnimator>(target);
            }
            spriteAnimator.Configure(spriteSet, visualRoot, bodyRenderer, shadowRenderer, visualScale, localOffset);

            CharacterAnimationDriver animDriver = target.GetComponent<CharacterAnimationDriver>();
            if (animDriver == null)
            {
                animDriver = Undo.AddComponent<CharacterAnimationDriver>(target);
            }
            animDriver.SetSpriteAnimator(spriteAnimator);

            EditorUtility.SetDirty(target);
            EditorUtility.SetDirty(spriteAnimator);
            EditorUtility.SetDirty(animDriver);
        }

        private static SpriteRenderer EnsureSpriteChild(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            GameObject childObj;
            if (child == null)
            {
                childObj = new GameObject(childName);
                Undo.RegisterCreatedObjectUndo(childObj, "Create " + childName);
                childObj.transform.SetParent(parent, false);
            }
            else
            {
                childObj = child.gameObject;
            }

            SpriteRenderer sr = childObj.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                sr = Undo.AddComponent<SpriteRenderer>(childObj);
            }

            return sr;
        }
    }
}
