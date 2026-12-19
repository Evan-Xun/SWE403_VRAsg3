using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Kitchen.Training;

[InitializeOnLoad]
static class BakeChineseInterior
{
    const string Flag = "Temp/BakeChinese.flag";
    const string AssetsPath = "Assets/_Kitchen/Training/ChineseInteriorSurfaces.asset";
    static BakeChineseInterior() { EditorApplication.update += Tick; }
    static void Tick()
    {
        if (!File.Exists(Flag) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
        File.Delete(Flag);
        var main = SceneManager.GetActiveScene();
        if (!main.path.EndsWith("/Restaurant.unity")) return;
        var portal = Object.FindObjectsByType<KitchenPortal>(FindObjectsSortMode.None).First(p => p.LevelId == 1);
        var router = Object.FindFirstObjectByType<PlazaLevelRouter>();
        var module = EditorSceneManager.OpenScene(portal.ScenePath, OpenSceneMode.Additive);
        var level = module.GetRootGameObjects().Select(g => g.GetComponent<KitchenLevel>()).First(l => l);
        SceneManager.MoveGameObjectToScene(level.gameObject, main);
        EditorSceneManager.CloseScene(module, true);
        level.transform.SetPositionAndRotation(portal.Room.position, portal.Room.rotation);
        var interior = new GameObject("Chinese Kitchen Interior");
        interior.transform.SetParent(level.transform, false);
        interior.AddComponent<ChineseKitchenInterior>();
        var builder = interior.AddComponent<ChineseStation>();
        builder.BuildInterior();
        Object.DestroyImmediate(builder);
        var colors = new Dictionary<Color,Material>();
        var library = new Mesh { name = "Kitchen surface library" };
        AssetDatabase.CreateAsset(library, AssetsPath);
        foreach (var renderer in interior.GetComponentsInChildren<Renderer>())
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            if (!block.isEmpty)
            {
                var color = block.GetColor("_Color");
                if (!colors.TryGetValue(color, out var mat))
                {
                    mat = new Material(renderer.sharedMaterial) { color = color, name = "Finish " + ColorUtility.ToHtmlStringRGB(color) };
                    colors.Add(color,mat);
                }
                renderer.sharedMaterial = mat;
                renderer.SetPropertyBlock(null);
            }
            foreach (var mat in renderer.sharedMaterials)
                if (mat && !EditorUtility.IsPersistent(mat)) AssetDatabase.AddObjectToAsset(mat,library);
        }
        foreach (var filter in interior.GetComponentsInChildren<MeshFilter>())
            if (filter.sharedMesh && !EditorUtility.IsPersistent(filter.sharedMesh)) AssetDatabase.AddObjectToAsset(filter.sharedMesh,library);
        var serialized = new SerializedObject(router);
        serialized.FindProperty("residentChinese").objectReferenceValue = level;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(main);
        if (!EditorSceneManager.SaveScene(main)) throw new IOException("Scene save failed");
        Selection.activeGameObject = interior;
        var view = SceneView.lastActiveSceneView;
        if (view) { view.Focus(); view.LookAtDirect(interior.transform.TransformPoint(new Vector3(0,1,1)), portal.Room.rotation, 5f); }
        Debug.Log("Saved resident Chinese kitchen: " + interior.GetComponentsInChildren<Renderer>().Length + " renderers");
    }
}
