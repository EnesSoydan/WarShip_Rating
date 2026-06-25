using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public class TestImageGenerator : MonoBehaviour
{
    [Header("Output")]
    public string outputFolderName = "Demo_Test_Gorselleri";
    public bool clearOutputFolderOnStart = true;
    public int imageCount = 24;
    public bool oneShipPerImage = true;
    public int imagesPerShip = 5;
    public int captureWidth = 1280;
    public int captureHeight = 720;
    public float delayBetweenShots = 0.08f;

    [Header("Framing")]
    [Range(0.55f, 0.9f)]
    public float screenFillPercentage = 0.80f;
    public float minPitch = 34f;
    public float maxPitch = 54f;
    public float modelYawCompensation = -25f;
    public float yawJitter = 12f;
    public float targetHeightOffsetRatio = 0.08f;
    public float cameraFov = 50f;

    [Header("Dataset Match")]
    public bool frameShipOnly = true;
    public bool autoMatchEquipmentSizeToDataset = true;
    [Range(0.02f, 0.12f)] public float anaTopTargetSqrtAreaFraction = 0.060f;
    [Range(0.02f, 0.14f)] public float vlsTargetSqrtAreaFraction = 0.070f;
    [Range(0.02f, 0.12f)] public float ciwsTargetSqrtAreaFraction = 0.055f;
    [Range(0.2f, 2f)] public float minEquipmentScaleMultiplier = 0.55f;
    [Range(1f, 4f)] public float maxEquipmentScaleMultiplier = 2.40f;
    [Range(1, 6)] public int equipmentScaleIterations = 3;

    [Header("Scene Objects")]
    public Camera targetCamera;
    public List<GameObject> targetObjects = new List<GameObject>();
    public List<Renderer> shipRenderers = new List<Renderer>();
    public List<Renderer> equipmentRenderers = new List<Renderer>();
    public Renderer oceanRenderer;
    public Light directionalLight;

    [Header("Material Colors")]
    public string oceanColorHex = "#192F4D";
    public string shipColorHex = "#2F3943";
    public string equipmentColorHex = "#4A5058";
    [Range(0f, 1f)] public float shipMetallic = 0.15f;
    [Range(0f, 1f)] public float shipSmoothness = 0.30f;
    [Range(0f, 1f)] public float equipmentMetallic = 0.25f;
    [Range(0f, 1f)] public float equipmentSmoothness = 0.20f;
    [Range(0f, 1f)] public float oceanMetallic = 0.0f;
    [Range(0f, 1f)] public float oceanSmoothness = 0.40f;

    [Header("Lighting")]
    public string ambientColorHex = "#404852";
    public float directionalLightIntensity = 1.45f;
    public Vector3 directionalLightEuler = new Vector3(45f, -35f, 0f);
    [Range(0f, 1f)] public float shadowStrength = 0.55f;

    private readonly float[] yawPresets = { 25f, 55f, 115f, 205f, 235f, 295f };
    private Camera cam;
    private string outputPath;
    private readonly Dictionary<Transform, Vector3> originalEquipmentScales = new Dictionary<Transform, Vector3>();
    private readonly Dictionary<GameObject, bool> originalActiveStates = new Dictionary<GameObject, bool>();

    private class ShipCaptureGroup
    {
        public GameObject shipRoot;
        public readonly List<GameObject> shipObjects = new List<GameObject>();
        public readonly List<GameObject> equipmentObjects = new List<GameObject>();
    }

    private void Start()
    {
        cam = ResolveCamera();
        if (cam == null)
        {
            Debug.LogError("TestImageGenerator could not find a Camera. Assign Target Camera or add a Main Camera to the scene.");
            StopPlayMode();
            return;
        }

        outputPath = Path.Combine(Application.dataPath, "..", outputFolderName);
        Directory.CreateDirectory(outputPath);
        if (clearOutputFolderOnStart)
        {
            ClearOutputImages(outputPath);
        }

        Screen.SetResolution(captureWidth, captureHeight, false);
        cam.fieldOfView = cameraFov;

        AutoCollectSceneObjects();
        CaptureOriginalEquipmentScales();
        ApplySceneLook();
        StartCoroutine(CaptureSequence());
    }

    private IEnumerator CaptureSequence()
    {
        yield return new WaitForEndOfFrame();

        if (oneShipPerImage)
        {
            yield return CaptureOneShipAtATime();
            yield break;
        }

        List<GameObject> frameObjects = ResolveFrameObjects();
        Bounds bounds = GetTotalBounds(frameObjects);
        if (bounds.size == Vector3.zero)
        {
            Debug.LogError("No visible target bounds found. Assign targetObjects or keep ship/equipment objects active.");
            StopPlayMode();
            yield break;
        }

        Vector3 targetCenter = bounds.center + Vector3.up * bounds.size.y * targetHeightOffsetRatio;
        float baseSize = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);

        for (int i = 0; i < imageCount; i++)
        {
            ResetEquipmentScales();

            float presetYaw = yawPresets[i % yawPresets.Length];
            float yaw = presetYaw + modelYawCompensation + Random.Range(-yawJitter, yawJitter);
            float pitch = Random.Range(minPitch, maxPitch);
            Quaternion cameraRotation = Quaternion.Euler(pitch, yaw, 0f);

            float distance = baseSize * 3.0f;
            for (int step = 0; step < 60; step++)
            {
                cam.transform.position = targetCenter - cameraRotation * Vector3.forward * distance;
                cam.transform.LookAt(targetCenter);

                Rect box = GetScreenBoundingBox(frameObjects);
                float fill = Mathf.Max(box.width / Screen.width, box.height / Screen.height);
                if (fill >= screenFillPercentage)
                {
                    distance *= 1.06f;
                    cam.transform.position = targetCenter - cameraRotation * Vector3.forward * distance;
                    cam.transform.LookAt(targetCenter);
                    break;
                }
                distance *= 0.94f;
            }

            MatchEquipmentSizeToTrainingDistribution();
            yield return new WaitForEndOfFrame();

            string fileName = string.Format("demo_test_{0:000}.png", i);
            ScreenCapture.CaptureScreenshot(Path.Combine(outputPath, fileName));
            yield return new WaitForSecondsRealtime(delayBetweenShots);
        }

        Debug.Log("Demo test image generation completed: " + outputPath);
        StopPlayMode();
    }

    private IEnumerator CaptureOneShipAtATime()
    {
        List<ShipCaptureGroup> groups = BuildShipCaptureGroups();
        if (groups.Count == 0)
        {
            Debug.LogError("No ship groups found. Keep ship objects active or add ship renderers/target objects.");
            StopPlayMode();
            yield break;
        }

        RememberActiveStates(groups);

        int globalIndex = 0;
        for (int shipIndex = 0; shipIndex < groups.Count; shipIndex++)
        {
            ShipCaptureGroup group = groups[shipIndex];
            SetOnlyGroupActive(groups, group);
            yield return new WaitForEndOfFrame();

            List<GameObject> frameObjects = group.shipObjects.Count > 0 ? group.shipObjects : new List<GameObject> { group.shipRoot };
            Bounds bounds = GetTotalBounds(frameObjects);
            if (bounds.size == Vector3.zero)
            {
                Debug.LogWarning("Skipping ship with empty bounds: " + (group.shipRoot != null ? group.shipRoot.name : "null"));
                continue;
            }

            Vector3 targetCenter = bounds.center + Vector3.up * bounds.size.y * targetHeightOffsetRatio;
            float baseSize = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);

            for (int shot = 0; shot < imagesPerShip; shot++)
            {
                ResetEquipmentScales();

                float presetYaw = yawPresets[(shipIndex * imagesPerShip + shot) % yawPresets.Length];
                float yaw = presetYaw + modelYawCompensation + Random.Range(-yawJitter, yawJitter);
                float pitch = Random.Range(minPitch, maxPitch);
                Quaternion cameraRotation = Quaternion.Euler(pitch, yaw, 0f);

                FrameCamera(targetCenter, frameObjects, cameraRotation, baseSize);
                MatchEquipmentSizeToTrainingDistribution();
                yield return new WaitForEndOfFrame();

                string safeShipName = MakeSafeFileName(group.shipRoot != null ? group.shipRoot.name : "ship");
                string fileName = string.Format("{0}_test_{1:000}.png", safeShipName, shot);
                ScreenCapture.CaptureScreenshot(Path.Combine(outputPath, fileName));
                globalIndex++;
                yield return new WaitForSecondsRealtime(delayBetweenShots);
            }
        }

        RestoreActiveStates();
        Debug.Log("One-ship demo test image generation completed: " + outputPath + " imageCount=" + globalIndex);
        StopPlayMode();
    }

    private void FrameCamera(Vector3 targetCenter, List<GameObject> frameObjects, Quaternion cameraRotation, float baseSize)
    {
        float distance = baseSize * 3.0f;
        for (int step = 0; step < 70; step++)
        {
            cam.transform.position = targetCenter - cameraRotation * Vector3.forward * distance;
            cam.transform.LookAt(targetCenter);

            Rect box = GetScreenBoundingBox(frameObjects);
            float fill = Mathf.Max(box.width / Screen.width, box.height / Screen.height);
            if (fill >= screenFillPercentage)
            {
                distance *= 1.04f;
                cam.transform.position = targetCenter - cameraRotation * Vector3.forward * distance;
                cam.transform.LookAt(targetCenter);
                break;
            }
            distance *= 0.94f;
        }
    }

    private Camera ResolveCamera()
    {
        if (targetCamera != null) return targetCamera;

        Camera componentCamera = GetComponent<Camera>();
        if (componentCamera != null)
        {
            targetCamera = componentCamera;
            return componentCamera;
        }

        if (Camera.main != null)
        {
            targetCamera = Camera.main;
            return Camera.main;
        }

        Camera sceneCamera = FindFirstObjectByType<Camera>();
        if (sceneCamera != null)
        {
            targetCamera = sceneCamera;
        }
        return sceneCamera;
    }

    private void StopPlayMode()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void AutoCollectSceneObjects()
    {
        if (directionalLight == null)
        {
            foreach (Light sceneLight in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (sceneLight.type == LightType.Directional)
                {
                    directionalLight = sceneLight;
                    break;
                }
            }
        }

        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                string objectName = NormalizeName(child.name);
                Renderer renderer = child.GetComponent<Renderer>();

                if (renderer != null && IsOceanName(objectName) && oceanRenderer == null)
                {
                    oceanRenderer = renderer;
                }

                if (renderer != null && IsEquipmentName(objectName) && !equipmentRenderers.Contains(renderer))
                {
                    equipmentRenderers.Add(renderer);
                    AddTarget(child.gameObject);
                }
                else if (renderer != null && IsShipName(objectName) && !shipRenderers.Contains(renderer))
                {
                    shipRenderers.Add(renderer);
                    AddTarget(child.gameObject);
                }
            }
        }
    }

    private List<ShipCaptureGroup> BuildShipCaptureGroups()
    {
        List<ShipCaptureGroup> groups = new List<ShipCaptureGroup>();
        Dictionary<GameObject, ShipCaptureGroup> byShipRoot = new Dictionary<GameObject, ShipCaptureGroup>();

        foreach (Renderer renderer in shipRenderers)
        {
            if (renderer == null) continue;
            Transform root = FindNamedRoot(renderer.transform, IsShipName);
            if (root == null) root = renderer.transform;
            if (!byShipRoot.TryGetValue(root.gameObject, out ShipCaptureGroup group))
            {
                group = new ShipCaptureGroup { shipRoot = root.gameObject };
                byShipRoot[root.gameObject] = group;
                groups.Add(group);
            }
            if (!group.shipObjects.Contains(renderer.gameObject))
            {
                group.shipObjects.Add(renderer.gameObject);
            }
        }

        if (groups.Count == 0)
        {
            foreach (GameObject target in targetObjects)
            {
                if (target == null) continue;
                Transform root = FindNamedRoot(target.transform, IsShipName);
                if (root == null) continue;
                if (!byShipRoot.TryGetValue(root.gameObject, out ShipCaptureGroup group))
                {
                    group = new ShipCaptureGroup { shipRoot = root.gameObject };
                    byShipRoot[root.gameObject] = group;
                    groups.Add(group);
                }
                if (!group.shipObjects.Contains(target))
                {
                    group.shipObjects.Add(target);
                }
            }
        }

        Dictionary<ShipCaptureGroup, Bounds> shipBounds = new Dictionary<ShipCaptureGroup, Bounds>();
        foreach (ShipCaptureGroup group in groups)
        {
            List<GameObject> frameObjects = group.shipObjects.Count > 0 ? group.shipObjects : new List<GameObject> { group.shipRoot };
            shipBounds[group] = GetTotalBounds(frameObjects);
        }

        foreach (Renderer renderer in equipmentRenderers)
        {
            if (renderer == null) continue;
            Transform equipmentRoot = FindEquipmentRoot(renderer);
            if (equipmentRoot == null) continue;

            ShipCaptureGroup selected = FindParentShipGroup(equipmentRoot, groups);
            if (selected == null)
            {
                selected = FindClosestShipGroup(renderer.bounds.center, groups, shipBounds);
            }
            if (selected == null) continue;

            if (!selected.equipmentObjects.Contains(equipmentRoot.gameObject))
            {
                selected.equipmentObjects.Add(equipmentRoot.gameObject);
            }
        }

        return groups;
    }

    private ShipCaptureGroup FindParentShipGroup(Transform equipmentRoot, List<ShipCaptureGroup> groups)
    {
        foreach (ShipCaptureGroup group in groups)
        {
            if (group == null || group.shipRoot == null) continue;
            if (equipmentRoot == group.shipRoot.transform || equipmentRoot.IsChildOf(group.shipRoot.transform))
            {
                return group;
            }
        }
        return null;
    }

    private ShipCaptureGroup FindClosestShipGroup(Vector3 point, List<ShipCaptureGroup> groups, Dictionary<ShipCaptureGroup, Bounds> shipBounds)
    {
        ShipCaptureGroup selected = null;
        float bestDistance = float.PositiveInfinity;

        foreach (ShipCaptureGroup group in groups)
        {
            if (group == null || !shipBounds.TryGetValue(group, out Bounds bounds) || bounds.size == Vector3.zero) continue;
            Bounds expanded = bounds;
            expanded.Expand(Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) * 0.25f);
            Vector3 closest = expanded.ClosestPoint(point);
            float distance = (closest - point).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                selected = group;
            }
        }

        return selected;
    }

    private Transform FindNamedRoot(Transform start, System.Func<string, bool> namePredicate)
    {
        Transform current = start;
        Transform best = null;
        while (current != null)
        {
            if (namePredicate(NormalizeName(current.name)))
            {
                best = current;
            }
            current = current.parent;
        }
        return best;
    }

    private void RememberActiveStates(List<ShipCaptureGroup> groups)
    {
        originalActiveStates.Clear();
        foreach (ShipCaptureGroup group in groups)
        {
            RememberActiveState(group.shipRoot);
            foreach (GameObject obj in group.shipObjects) RememberActiveState(obj);
            foreach (GameObject obj in group.equipmentObjects) RememberActiveState(obj);
        }
    }

    private void RememberActiveState(GameObject obj)
    {
        if (obj == null || originalActiveStates.ContainsKey(obj)) return;
        originalActiveStates[obj] = obj.activeSelf;
    }

    private void SetOnlyGroupActive(List<ShipCaptureGroup> groups, ShipCaptureGroup selected)
    {
        foreach (ShipCaptureGroup group in groups)
        {
            bool active = group == selected;
            if (group.shipRoot != null) group.shipRoot.SetActive(active);
            foreach (GameObject obj in group.shipObjects)
            {
                if (obj != null) obj.SetActive(active);
            }
            foreach (GameObject obj in group.equipmentObjects)
            {
                if (obj != null) obj.SetActive(active);
            }
        }
        Physics.SyncTransforms();
    }

    private void RestoreActiveStates()
    {
        foreach (KeyValuePair<GameObject, bool> entry in originalActiveStates)
        {
            if (entry.Key != null)
            {
                entry.Key.SetActive(entry.Value);
            }
        }
        Physics.SyncTransforms();
    }

    private void ClearOutputImages(string folder)
    {
        foreach (string file in Directory.GetFiles(folder, "*.png"))
        {
            File.Delete(file);
        }
    }

    private string MakeSafeFileName(string value)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalid, '_');
        }
        return value.Replace(' ', '_');
    }

    private List<GameObject> ResolveFrameObjects()
    {
        if (frameShipOnly)
        {
            List<GameObject> shipObjects = BuildObjectsFromRenderers(shipRenderers);
            if (shipObjects.Count > 0)
            {
                return shipObjects;
            }
        }

        return targetObjects;
    }

    private List<GameObject> BuildObjectsFromRenderers(List<Renderer> renderers)
    {
        List<GameObject> objects = new List<GameObject>();
        HashSet<GameObject> seen = new HashSet<GameObject>();

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;
            GameObject obj = renderer.gameObject;
            if (obj == null || seen.Contains(obj)) continue;
            seen.Add(obj);
            objects.Add(obj);
        }

        return objects;
    }

    private void CaptureOriginalEquipmentScales()
    {
        originalEquipmentScales.Clear();

        foreach (Renderer renderer in equipmentRenderers)
        {
            Transform root = FindEquipmentRoot(renderer);
            if (root == null || originalEquipmentScales.ContainsKey(root)) continue;
            originalEquipmentScales[root] = root.localScale;
        }
    }

    private void ResetEquipmentScales()
    {
        foreach (KeyValuePair<Transform, Vector3> entry in originalEquipmentScales)
        {
            if (entry.Key == null) continue;
            entry.Key.localScale = entry.Value;
        }
        Physics.SyncTransforms();
    }

    private void MatchEquipmentSizeToTrainingDistribution()
    {
        if (!autoMatchEquipmentSizeToDataset || originalEquipmentScales.Count == 0) return;

        foreach (KeyValuePair<Transform, Vector3> entry in originalEquipmentScales)
        {
            Transform equipmentRoot = entry.Key;
            if (equipmentRoot == null || !equipmentRoot.gameObject.activeInHierarchy) continue;

            int classId = ResolveEquipmentClassId(equipmentRoot);
            float targetFraction = ResolveTargetSqrtAreaFraction(classId);
            if (targetFraction <= 0f) continue;

            float multiplier = 1f;
            equipmentRoot.localScale = entry.Value;
            Physics.SyncTransforms();

            for (int attempt = 0; attempt < equipmentScaleIterations; attempt++)
            {
                Rect box = GetScreenBoundingBox(equipmentRoot.gameObject);
                float widthFraction = box.width / Screen.width;
                float heightFraction = box.height / Screen.height;
                float currentFraction = Mathf.Sqrt(Mathf.Max(0.000001f, widthFraction * heightFraction));
                if (currentFraction <= 0.0001f) break;

                float correction = targetFraction / currentFraction;
                multiplier = Mathf.Clamp(multiplier * correction, minEquipmentScaleMultiplier, maxEquipmentScaleMultiplier);
                equipmentRoot.localScale = entry.Value * multiplier;
                Physics.SyncTransforms();

                if (Mathf.Abs(currentFraction - targetFraction) <= targetFraction * 0.08f)
                {
                    break;
                }
            }
        }
    }

    private Transform FindEquipmentRoot(Renderer renderer)
    {
        if (renderer == null) return null;

        Transform current = renderer.transform;
        Transform bestMatch = null;
        while (current != null)
        {
            if (IsEquipmentName(NormalizeName(current.name)))
            {
                bestMatch = current;
            }
            current = current.parent;
        }

        return bestMatch != null ? bestMatch : renderer.transform;
    }

    private int ResolveEquipmentClassId(Transform equipmentRoot)
    {
        if (equipmentRoot == null) return -1;

        foreach (Transform child in equipmentRoot.GetComponentsInChildren<Transform>(true))
        {
            string objectName = NormalizeName(child.name);
            if (IsAnaTopName(objectName)) return 0;
            if (objectName.Contains("vls")) return 1;
            if (objectName.Contains("ciws")) return 2;
        }

        string rootName = NormalizeName(equipmentRoot.name);
        if (IsAnaTopName(rootName)) return 0;
        if (rootName.Contains("vls")) return 1;
        if (rootName.Contains("ciws")) return 2;
        return -1;
    }

    private float ResolveTargetSqrtAreaFraction(int classId)
    {
        if (classId == 0) return anaTopTargetSqrtAreaFraction;
        if (classId == 1) return vlsTargetSqrtAreaFraction;
        if (classId == 2) return ciwsTargetSqrtAreaFraction;
        return 0f;
    }

    private void AddTarget(GameObject target)
    {
        if (!targetObjects.Contains(target))
        {
            targetObjects.Add(target);
        }
    }

    private void ApplySceneLook()
    {
        ApplyMaterialSettings(oceanRenderer, oceanColorHex, oceanMetallic, oceanSmoothness);
        foreach (Renderer renderer in shipRenderers)
        {
            ApplyMaterialSettings(renderer, shipColorHex, shipMetallic, shipSmoothness);
        }
        foreach (Renderer renderer in equipmentRenderers)
        {
            ApplyMaterialSettings(renderer, equipmentColorHex, equipmentMetallic, equipmentSmoothness);
        }

        if (directionalLight != null)
        {
            directionalLight.transform.rotation = Quaternion.Euler(directionalLightEuler);
            directionalLight.intensity = directionalLightIntensity;
            directionalLight.color = Color.white;
            directionalLight.shadows = LightShadows.Soft;
            directionalLight.shadowStrength = shadowStrength;
        }

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = ParseColor(ambientColorHex, new Color(0.25f, 0.28f, 0.32f));
    }

    private void ApplyMaterialSettings(Renderer renderer, string colorHex, float metallic, float smoothness)
    {
        if (renderer == null) return;

        Color color = ParseColor(colorHex, Color.gray);
        foreach (Material material in renderer.materials)
        {
            if (material == null) continue;

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            else material.color = color;

            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
        }
    }

    private Color ParseColor(string hex, Color fallback)
    {
        if (ColorUtility.TryParseHtmlString(hex, out Color color))
        {
            return color;
        }
        return fallback;
    }

    private Bounds GetTotalBounds(List<GameObject> objects)
    {
        Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool found = false;

        foreach (GameObject obj in objects)
        {
            if (obj == null || !obj.activeInHierarchy) continue;

            foreach (Renderer renderer in obj.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                if (IsIgnoredRenderer(renderer)) continue;

                if (!found)
                {
                    bounds = renderer.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
        }

        return found ? bounds : new Bounds(Vector3.zero, Vector3.zero);
    }

    private Rect GetScreenBoundingBox(GameObject obj)
    {
        List<GameObject> objects = new List<GameObject>();
        if (obj != null)
        {
            objects.Add(obj);
        }
        return GetScreenBoundingBox(objects);
    }

    private Rect GetScreenBoundingBox(List<GameObject> objects)
    {
        float minX = Screen.width;
        float minY = Screen.height;
        float maxX = 0f;
        float maxY = 0f;
        bool foundAny = false;

        foreach (GameObject obj in objects)
        {
            if (obj == null || !obj.activeInHierarchy) continue;

            foreach (Renderer renderer in obj.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                if (IsIgnoredRenderer(renderer)) continue;

                Bounds bounds = renderer.bounds;
                Vector3 min = bounds.min;
                Vector3 max = bounds.max;
                Vector3[] corners =
                {
                    new Vector3(min.x, min.y, min.z),
                    new Vector3(min.x, min.y, max.z),
                    new Vector3(min.x, max.y, min.z),
                    new Vector3(min.x, max.y, max.z),
                    new Vector3(max.x, min.y, min.z),
                    new Vector3(max.x, min.y, max.z),
                    new Vector3(max.x, max.y, min.z),
                    new Vector3(max.x, max.y, max.z)
                };

                foreach (Vector3 corner in corners)
                {
                    Vector3 screen = cam.WorldToScreenPoint(corner);
                    if (screen.z <= 0f) continue;

                    minX = Mathf.Min(minX, screen.x);
                    minY = Mathf.Min(minY, screen.y);
                    maxX = Mathf.Max(maxX, screen.x);
                    maxY = Mathf.Max(maxY, screen.y);
                    foundAny = true;
                }
            }
        }

        if (!foundAny) return new Rect(0f, 0f, 0f, 0f);

        minX = Mathf.Clamp(minX, 0f, Screen.width);
        maxX = Mathf.Clamp(maxX, 0f, Screen.width);
        minY = Mathf.Clamp(minY, 0f, Screen.height);
        maxY = Mathf.Clamp(maxY, 0f, Screen.height);
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    private bool IsIgnoredRenderer(Renderer renderer)
    {
        if (renderer is ParticleSystemRenderer || renderer is TrailRenderer) return true;
        string objectName = NormalizeName(renderer.gameObject.name);
        return IsOceanName(objectName) || objectName.Contains("plane");
    }

    private bool IsShipName(string objectName)
    {
        return objectName.Contains("ucakgemisi")
            || objectName.Contains("firkateyn")
            || objectName.Contains("hucumbot")
            || objectName.Contains("muhrip");
    }

    private bool IsEquipmentName(string objectName)
    {
        return IsAnaTopName(objectName)
            || objectName.Contains("vls")
            || objectName.Contains("ciws");
    }

    private bool IsAnaTopName(string objectName)
    {
        return objectName.Contains("ana_top") || objectName.Contains("anatop");
    }

    private bool IsOceanName(string objectName)
    {
        return objectName.Contains("okyanus")
            || objectName.Contains("ocean")
            || objectName.Contains("water");
    }

    private string NormalizeName(string value)
    {
        return value.ToLowerInvariant()
            .Replace("ı", "i")
            .Replace("ğ", "g")
            .Replace("ü", "u")
            .Replace("ş", "s")
            .Replace("ö", "o")
            .Replace("ç", "c")
            .Replace("ı", "i")
            .Replace("ğ", "g")
            .Replace("ü", "u")
            .Replace("ş", "s")
            .Replace("ö", "o")
            .Replace("ç", "c");
    }
}
