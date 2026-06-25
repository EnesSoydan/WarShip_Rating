using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

public class ShipEquipmentDatasetGenerator : MonoBehaviour
{
    public enum LocalAxis
    {
        PositiveY,
        NegativeY,
        PositiveX,
        NegativeX,
        PositiveZ,
        NegativeZ
    }

    public enum ContactAnchorMode
    {
        Pivot,
        BoundsBottom,
        MeshPercentile
    }

    [System.Serializable]
    public class ShipTarget
    {
        public GameObject shipObject;
        public float cameraYawOffset = 0f;
        public Vector3 cameraCenterOffset = Vector3.zero;
        public List<EquipmentMountPoint> mountPoints = new List<EquipmentMountPoint>();
        public List<EquipmentScaleOverride> scaleOverrides = new List<EquipmentScaleOverride>();
    }

    [System.Serializable]
    public class EquipmentMountPoint
    {
        public Transform point;
        public List<int> allowedClassIDs = new List<int>();
        public float randomRadius = 0.0f;
        public float yawOffset = 0f;
        public bool randomYaw = false;
        public bool alignToPointRotation = true;
        public bool allowReuse = false;
        public float surfaceOffset = 0.03f;
        public Vector3 localPositionJitter = Vector3.zero;
    }

    [System.Serializable]
    public class EquipmentTemplate
    {
        public GameObject prefabOrSceneObject;
        public int classID;
        public string className = "equipment";
        public int minCount = 1;
        public int maxCount = 2;
        public Vector3 localScale = Vector3.one;
        public LocalAxis modelUpAxis = LocalAxis.PositiveZ;
        public LocalAxis modelForwardAxis = LocalAxis.PositiveX;
        public float yawOffset = 0f;
        public Vector3 rotationOffsetEuler = Vector3.zero;
        public float surfaceOffset = 0.03f;
        public bool alignToSurface = true;
        public ContactAnchorMode contactAnchorMode = ContactAnchorMode.BoundsBottom;
        public Vector3 localContactOffset = Vector3.zero;
        public Vector3 localHorizontalCenterOffset = Vector3.zero;
        [Range(0f, 0.9f)] public float contactHeightPercentile = 0.25f;
        [Range(0.01f, 0.5f)] public float contactBandRatio = 0.20f;
        public float extraVerticalOffset = 0f;
    }

    [System.Serializable]
    public class EquipmentScaleOverride
    {
        public GameObject equipmentPrefabOrSceneObject;
        public Vector3 localScale = Vector3.one;
    }

    [Header("Dataset")]
    public string datasetFolderName = "Ship_Equipment_On_Ship_Dataset";
    public bool clearOutputFolderOnStart = true;
    public int imagesPerShip = 250;
    [Range(0f, 0.5f)] public float validRatio = 0.2f;
    public int captureWidth = 1280;
    public int captureHeight = 720;
    public float delayBetweenShots = 0.04f;

    [Header("Objects")]
    public List<ShipTarget> ships = new List<ShipTarget>();
    public List<EquipmentTemplate> equipmentTemplates = new List<EquipmentTemplate>();
    public Camera targetCamera;

    [Header("Equipment Count")]
    public bool useTotalEquipmentCountPerImage = true;
    public int minEquipmentPerImage = 1;
    public int maxEquipmentPerImage = 2;
    public bool preferClassDiversity = true;
    public bool balanceFirstEquipmentClassAcrossImages = true;

    [Header("Placement")]
    public int placementAttempts = 100;
    public float rayHeight = 80f;
    [Range(0f, 1f)] public float minSurfaceUpDot = 0.45f;
    public float minDistanceBetweenEquipment = 1.0f;
    public bool avoidRendererBoundsOverlap = true;
    public bool randomizeEquipmentYaw = true;
    public bool useMountPointsWhenAvailable = true;
    public bool allowRaycastFallbackIfMountFails = false;
    public bool preserveExactMountPointPositions = true;
    public float mountPointBoundsMargin = 2.0f;
    public bool snapMountPointsToShipSurface = true;
    public bool snapMountToClosestShipSurface = false;
    public bool searchNearbyMountSurface = true;
    public float mountSnapSearchRadius = 0.25f;
    public float mountSnapRayHeight = 40.0f;
    public float mountSnapRayDepth = 120.0f;
    public bool centerEquipmentOnMount = true;
    public bool centerHorizontalUsingObjectPivot = true;
    public bool lockHorizontalToMountPoint = true;
    public bool keepEquipmentUpright = true;
    public bool preferMountHeightWhenSnapping = true;
    public bool forceZeroSurfaceOffset = true;
    public bool forceRendererBottomContact = true;
    public bool autoTuneContactAnchors = true;
    public bool autoTuneHorizontalAnchors = true;
    public bool useSurfaceNormalForMountUp = true;
    public bool useStableEquipmentCameraAngles = true;
    public bool trustExactMountPointsForSupport = true;
    public bool autoShrinkEquipmentToFitMount = true;
    [Range(0.3f, 1f)] public float minAutoFitScaleFactor = 0.55f;
    [Range(0.5f, 0.98f)] public float autoFitScaleStep = 0.85f;
    public bool skipCiwsOnVerySmallShips = false;
    public float ciwsSmallShipScaleThreshold = 20f;
    public bool requireShipSupportUnderEquipment = true;
    [Range(0f, 1f)] public float supportRadiusRatio = 0.35f;
    [Range(0.2f, 1f)] public float minSupportSampleRatio = 0.6f;
    public bool requireFootprintSupport = true;
    [Range(0.2f, 1f)] public float footprintSupportExtentRatio = 0.65f;
    [Range(0.6f, 1f)] public float minFootprintSupportRatio = 0.9f;
    public float maxBottomSurfaceGap = 0.15f;
    public bool dropEquipmentToShipBelow = true;
    public float dropRayHeight = 200.0f;
    public float dropRayDepth = 400.0f;

    [Header("Visibility")]
    public bool autoScaleSmallEquipmentForVisibility = true;
    public bool optimizeAnaTopYawForCamera = true;
    [Range(0.02f, 0.2f)] public float anaTopMinVisibleBoxFraction = 0.085f;
    [Range(0.02f, 0.2f)] public float vlsMinVisibleBoxFraction = 0.055f;
    [Range(0.02f, 0.2f)] public float ciwsMinVisibleBoxFraction = 0.08f;
    [Range(1f, 4f)] public float maxVisibilityScaleMultiplier = 3.2f;
    [Range(1.01f, 1.8f)] public float visibilityScaleStep = 1.28f;
    public bool tintSpawnedEquipmentForVisibility = true;
    public string spawnedEquipmentColorHex = "#6E7880";

    [Header("Camera")]
    [Range(0.45f, 0.9f)] public float screenFillPercentage = 0.78f;
    public float cameraFov = 50f;
    public float minPitch = 48f;
    public float maxPitch = 66f;
    public float yawJitter = 14f;
    public float modelYawCompensation = -25f;
    public float[] yawPresets = { 25f, 55f, 115f, 205f, 235f, 295f };

    [Header("Lighting Optional")]
    public Light directionalLight;
    public bool configureLighting = true;
    public float directionalLightIntensity = 1.45f;
    public Vector3 directionalLightEuler = new Vector3(45f, -35f, 0f);
    [Range(0f, 1f)] public float shadowStrength = 0.55f;
    public string ambientColorHex = "#404852";

    private Camera cam;
    private string datasetRoot;
    private string trainImagesPath;
    private string trainLabelsPath;
    private string validImagesPath;
    private string validLabelsPath;
    private int globalImageIndex = 0;
    private readonly List<GameObject> spawnedEquipment = new List<GameObject>();
    private readonly HashSet<Transform> usedMountPoints = new HashSet<Transform>();
    private readonly Dictionary<Mesh, Vector3[]> meshSampleCache = new Dictionary<Mesh, Vector3[]>();
    private const int MaxContactMeshSamplesPerMesh = 400;
    private const int MaxContactMeshSamplesTotal = 4000;
    private bool stopPlayModeRequested = false;

    private void Start()
    {
        cam = ResolveCamera();
        if (cam == null)
        {
            Debug.LogError("Camera bulunamadi. Target Camera alanina Main Camera'yi ver veya scripti Main Camera'ya ekle.");
            StopPlayMode();
            return;
        }

        if (ships == null || equipmentTemplates == null || ships.Count == 0 || equipmentTemplates.Count == 0)
        {
            Debug.LogError("Ships ve Equipment Templates listelerini Inspector'da doldurmalisin.");
            StopPlayMode();
            return;
        }

        Screen.SetResolution(captureWidth, captureHeight, false);
        cam.fieldOfView = cameraFov;
        cam.aspect = (float)captureWidth / captureHeight;

        NormalizeRuntimeSettings();
        PrepareDatasetFolders();
        WriteDataYaml();
        HideEquipmentTemplates();
        HideLooseSceneEquipmentObjects();
        ConfigureLighting();

        foreach (ShipTarget ship in ships)
        {
            if (ship == null) continue;
            if (ship.shipObject != null) ship.shipObject.SetActive(false);
        }

        StartCoroutine(GenerateDataset());
    }

    private IEnumerator GenerateDataset()
    {
        for (int shipIndex = 0; shipIndex < ships.Count; shipIndex++)
        {
            ShipTarget ship = ships[shipIndex];
            if (ship == null) continue;
            if (ship.shipObject == null) continue;

            ship.shipObject.SetActive(true);
            EnsureColliders(ship.shipObject);
            yield return new WaitForEndOfFrame();

            Bounds shipBounds = GetTotalBounds(ship.shipObject);
            if (shipBounds.size == Vector3.zero)
            {
                Debug.LogWarning("Bounds bulunamadi: " + ship.shipObject.name);
                ship.shipObject.SetActive(false);
                continue;
            }

            for (int imageIndex = 0; imageIndex < imagesPerShip; imageIndex++)
            {
                ClearSpawnedEquipment();
                usedMountPoints.Clear();
                List<PlacedEquipment> placed = PlaceEquipmentOnShip(ship, shipBounds);
                if (placed.Count == 0)
                {
                    Debug.LogWarning("Donanim yerlestirilemedi: " + ship.shipObject.name);
                    continue;
                }

                FrameCamera(ship, shipBounds, shipIndex, imageIndex);
                yield return new WaitForEndOfFrame();
                EnsureMinimumVisibleEquipmentSize(placed, ship.shipObject);
                yield return new WaitForEndOfFrame();

                string split = IsValidSample(globalImageIndex) ? "valid" : "train";
                string imagePath = Path.Combine(split == "valid" ? validImagesPath : trainImagesPath, FileBaseName(ship, imageIndex) + ".png");
                string labelPath = Path.Combine(split == "valid" ? validLabelsPath : trainLabelsPath, FileBaseName(ship, imageIndex) + ".txt");

                RenderTexture renderTexture = RenderCameraToTexture();
                string labels = BuildYoloLabels(placed);
                if (!string.IsNullOrWhiteSpace(labels))
                {
                    SaveRenderTexturePng(renderTexture, imagePath);
                    File.WriteAllText(labelPath, labels);
                    globalImageIndex++;
                }
                ReleaseRenderTexture(renderTexture);

                yield return new WaitForSecondsRealtime(delayBetweenShots);
            }

            ClearSpawnedEquipment();
            ship.shipObject.SetActive(false);
        }

        WriteDataYaml();
        Debug.Log("Gemi ustu donanim dataset uretimi tamamlandi: " + datasetRoot);
        StopPlayMode();
    }

#if UNITY_EDITOR
    public void GenerateDatasetEditorBatch(int targetTrainImageCount)
    {
        cam = ResolveCamera();
        if (cam == null)
        {
            Debug.LogError("Camera bulunamadi. Target Camera alanina Main Camera'yi ver veya scripti Main Camera'ya ekle.");
            return;
        }

        if (ships == null || equipmentTemplates == null || ships.Count == 0 || equipmentTemplates.Count == 0)
        {
            Debug.LogError("Ships ve Equipment Templates listelerini Inspector'da doldurmalisin.");
            return;
        }

        globalImageIndex = 0;
        cam.fieldOfView = cameraFov;
        cam.aspect = (float)captureWidth / captureHeight;
        NormalizeRuntimeSettings();
        PrepareDatasetFolders();
        WriteDataYaml();
        HideEquipmentTemplates();
        HideLooseSceneEquipmentObjects();
        ConfigureLighting();

        foreach (ShipTarget ship in ships)
        {
            if (ship == null || ship.shipObject == null) continue;
            ship.shipObject.SetActive(false);
        }

        int trainImageCount = 0;
        for (int shipIndex = 0; shipIndex < ships.Count && trainImageCount < targetTrainImageCount; shipIndex++)
        {
            ShipTarget ship = ships[shipIndex];
            if (ship == null || ship.shipObject == null) continue;

            ship.shipObject.SetActive(true);
            EnsureColliders(ship.shipObject);
            Physics.SyncTransforms();

            Bounds shipBounds = GetTotalBounds(ship.shipObject);
            if (shipBounds.size == Vector3.zero)
            {
                Debug.LogWarning("Bounds bulunamadi: " + ship.shipObject.name);
                ship.shipObject.SetActive(false);
                continue;
            }

            for (int imageIndex = 0; imageIndex < imagesPerShip && trainImageCount < targetTrainImageCount; imageIndex++)
            {
                ClearSpawnedEquipment();
                usedMountPoints.Clear();
                List<PlacedEquipment> placed = PlaceEquipmentOnShip(ship, shipBounds);
                if (placed.Count == 0)
                {
                    Debug.LogWarning("Donanim yerlestirilemedi: " + ship.shipObject.name);
                    continue;
                }

                FrameCamera(ship, shipBounds, shipIndex, imageIndex);
                Physics.SyncTransforms();
                EnsureMinimumVisibleEquipmentSize(placed, ship.shipObject);
                Physics.SyncTransforms();

                string split = IsValidSample(globalImageIndex) ? "valid" : "train";
                string imagePath = Path.Combine(split == "valid" ? validImagesPath : trainImagesPath, FileBaseName(ship, imageIndex) + ".png");
                string labelPath = Path.Combine(split == "valid" ? validLabelsPath : trainLabelsPath, FileBaseName(ship, imageIndex) + ".txt");

                RenderTexture renderTexture = RenderCameraToTexture();
                string labels = BuildYoloLabels(placed);
                if (!string.IsNullOrWhiteSpace(labels))
                {
                    SaveRenderTexturePng(renderTexture, imagePath);
                    File.WriteAllText(labelPath, labels);
                    if (split == "train")
                    {
                        trainImageCount++;
                    }
                    globalImageIndex++;
                }
                ReleaseRenderTexture(renderTexture);
            }

            ClearSpawnedEquipment();
            ship.shipObject.SetActive(false);
        }

        ClearSpawnedEquipment();
        WriteDataYaml();
        Debug.Log("Editor batch dataset uretimi tamamlandi. Train image count = " + trainImageCount);
    }
#endif

    private List<PlacedEquipment> PlaceEquipmentOnShip(ShipTarget ship, Bounds shipBounds)
    {
        List<PlacedEquipment> placed = new List<PlacedEquipment>();
        List<EquipmentTemplate> validTemplates = equipmentTemplates
            .Where(template => template != null && template.prefabOrSceneObject != null)
            .Where(template => IsTemplateUsableForShip(ship, template))
            .ToList();

        if (useTotalEquipmentCountPerImage)
        {
            int minCount = Mathf.Max(1, minEquipmentPerImage);
            int maxCount = Mathf.Max(minCount, maxEquipmentPerImage);
            int targetCount = Random.Range(minCount, maxCount + 1);
            int maxAttempts = Mathf.Max(placementAttempts, validTemplates.Count * targetCount * 12);
            Dictionary<int, int> placedByClass = new Dictionary<int, int>();
            int preferredFirstClassID = ResolveBalancedFirstClassID(validTemplates);

            for (int attempt = 0; attempt < maxAttempts && placed.Count < targetCount; attempt++)
            {
                bool tryUnusedClassFirst = attempt < validTemplates.Count * 5;
                int preferredClassID = placed.Count == 0 && attempt < validTemplates.Count * 4
                    ? preferredFirstClassID
                    : -1;
                EquipmentTemplate template = PickTemplateForImage(validTemplates, placedByClass, tryUnusedClassFirst, preferredClassID);
                if (template == null) break;

                GameObject instance = TryPlaceSingleEquipment(ship, shipBounds, template, placed);
                if (instance == null) continue;

                placed.Add(new PlacedEquipment { instance = instance, template = template, classID = template.classID, className = template.className });
                spawnedEquipment.Add(instance);

                if (!placedByClass.ContainsKey(template.classID))
                {
                    placedByClass[template.classID] = 0;
                }
                placedByClass[template.classID]++;
            }

            return placed;
        }

        foreach (EquipmentTemplate template in validTemplates)
        {
            int count = Random.Range(Mathf.Min(template.minCount, template.maxCount), Mathf.Max(template.minCount, template.maxCount) + 1);

            for (int i = 0; i < count; i++)
            {
                GameObject instance = TryPlaceSingleEquipment(ship, shipBounds, template, placed);
                if (instance != null)
                {
                    placed.Add(new PlacedEquipment { instance = instance, template = template, classID = template.classID, className = template.className });
                    spawnedEquipment.Add(instance);
                }
            }
        }

        return placed;
    }

    private bool IsTemplateUsableForShip(ShipTarget ship, EquipmentTemplate template)
    {
        if (ship == null || template == null) return false;
        if (skipCiwsOnVerySmallShips && template.classID == 2)
        {
            Vector3 scale = ResolveScale(ship, template);
            float maxScale = Mathf.Max(scale.x, scale.y, scale.z);
            if (maxScale < ciwsSmallShipScaleThreshold)
            {
                return false;
            }
        }

        return true;
    }

    private int ResolveBalancedFirstClassID(List<EquipmentTemplate> templates)
    {
        if (!balanceFirstEquipmentClassAcrossImages || templates == null || templates.Count == 0)
        {
            return -1;
        }

        List<int> classIDs = templates
            .Select(template => template.classID)
            .Distinct()
            .OrderBy(classID => classID)
            .ToList();
        if (classIDs.Count == 0) return -1;

        return classIDs[Mathf.Abs(globalImageIndex) % classIDs.Count];
    }

    private EquipmentTemplate PickTemplateForImage(
        List<EquipmentTemplate> templates,
        Dictionary<int, int> placedByClass,
        bool tryUnusedClassFirst,
        int preferredClassID)
    {
        List<EquipmentTemplate> available = templates
            .Where(template =>
            {
                int maxForClass = Mathf.Max(1, template.maxCount);
                int currentCount = placedByClass.TryGetValue(template.classID, out int count) ? count : 0;
                return currentCount < maxForClass;
            })
            .ToList();

        if (available.Count == 0) return null;

        if (preferredClassID >= 0)
        {
            List<EquipmentTemplate> preferred = available
                .Where(template => template.classID == preferredClassID)
                .ToList();
            if (preferred.Count > 0)
            {
                return preferred[Random.Range(0, preferred.Count)];
            }
        }

        if (preferClassDiversity && tryUnusedClassFirst)
        {
            List<EquipmentTemplate> unusedClasses = available
                .Where(template => !placedByClass.ContainsKey(template.classID))
                .ToList();
            if (unusedClasses.Count > 0)
            {
                return unusedClasses[Random.Range(0, unusedClasses.Count)];
            }
        }

        return available[Random.Range(0, available.Count)];
    }

    private GameObject TryPlaceSingleEquipment(
        ShipTarget ship,
        Bounds shipBounds,
        EquipmentTemplate template,
        List<PlacedEquipment> alreadyPlaced)
    {
        Vector3 scale = ResolveScale(ship, template);

        if (useMountPointsWhenAvailable && ship.mountPoints != null && ship.mountPoints.Count > 0)
        {
            GameObject mountInstance = TryPlaceOnMountPoint(ship, shipBounds, template, scale, alreadyPlaced);
            if (mountInstance != null || !allowRaycastFallbackIfMountFails)
            {
                return mountInstance;
            }
        }

        for (int attempt = 0; attempt < placementAttempts; attempt++)
        {
            if (!TryFindSurfacePoint(ship.shipObject, shipBounds, out Vector3 point, out Vector3 normal)) continue;

            Quaternion rotation = Quaternion.identity;
            float yaw = template.yawOffset;
            if (randomizeEquipmentYaw) yaw += Random.Range(0f, 360f);

            if (template.alignToSurface)
            {
                rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, yaw, 0f);
            }
            else
            {
                rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            GameObject instance = Instantiate(template.prefabOrSceneObject, point, rotation);
            instance.name = template.prefabOrSceneObject.name + "_spawned";
            instance.SetActive(true);
            instance.transform.localScale = scale;
            ApplySpawnedEquipmentVisibilityMaterial(instance);

            float effectiveSurfaceOffset = forceZeroSurfaceOffset ? 0f : template.surfaceOffset;
            FitEquipmentToMount(instance, point, normal, effectiveSurfaceOffset + template.extraVerticalOffset, template);
            if (dropEquipmentToShipBelow)
            {
                DropEquipmentToShipBelow(instance, ship.shipObject, template, effectiveSurfaceOffset + template.extraVerticalOffset);
            }
            if (autoShrinkEquipmentToFitMount)
            {
                ShrinkEquipmentUntilSupported(instance, ship.shipObject, point, normal, effectiveSurfaceOffset + template.extraVerticalOffset, template);
            }
            if (!IsContactOnSurface(instance, point.y, effectiveSurfaceOffset + template.extraVerticalOffset, template))
            {
                DestroyGeneratedObject(instance);
                continue;
            }

            if (IsPlacementAcceptable(instance, ship.shipObject, shipBounds, alreadyPlaced, template, false))
            {
                return instance;
            }

            DestroyGeneratedObject(instance);
        }

        return null;
    }

    private GameObject TryPlaceOnMountPoint(
        ShipTarget ship,
        Bounds shipBounds,
        EquipmentTemplate template,
        Vector3 scale,
        List<PlacedEquipment> alreadyPlaced)
    {
        List<EquipmentMountPoint> candidates = ship.mountPoints
            .Where(point => point != null)
            .Where(point => IsMountPointCompatible(point, template.classID))
            .OrderBy(_ => Random.value)
            .ToList();

        foreach (EquipmentMountPoint mountPoint in candidates)
        {
            if (mountPoint.point == null) continue;
            Vector3 snappedMountPoint = mountPoint.point.position;
            Vector3 snappedNormal = mountPoint.point.up;
            if (snapMountPointsToShipSurface)
            {
                if (!TrySnapMountToShipSurface(ship.shipObject, shipBounds, mountPoint.point.position, out snappedMountPoint, out snappedNormal))
                {
                    Debug.LogWarning("Mount point gemi yuzeyine snap edilemedi ve atlandi: " + mountPoint.point.name + " / " + ship.shipObject.name);
                    continue;
                }
            }

            if (!IsMountPointInsideShipArea(snappedMountPoint, shipBounds))
            {
                Debug.LogWarning("Mount point gemiden uzak gorunuyor ve atlandi: " + mountPoint.point.name + " / " + ship.shipObject.name);
                continue;
            }
            if (!mountPoint.allowReuse && usedMountPoints.Contains(mountPoint.point)) continue;

            for (int attempt = 0; attempt < Mathf.Max(1, placementAttempts / 5); attempt++)
            {
                Vector3 position = GetMountPosition(mountPoint, snappedMountPoint);
                Vector3 surfaceNormal = snappedNormal;
                if (snapMountPointsToShipSurface)
                {
                    TrySnapMountToShipSurface(ship.shipObject, shipBounds, position, out position, out surfaceNormal);
                }
                Quaternion rotation = GetMountRotation(mountPoint, template, surfaceNormal);

                GameObject instance = Instantiate(template.prefabOrSceneObject, position, rotation);
                instance.name = template.prefabOrSceneObject.name + "_spawned";
                instance.SetActive(true);
                instance.transform.localScale = scale;
                ApplySpawnedEquipmentVisibilityMaterial(instance);

                float effectiveSurfaceOffset = forceZeroSurfaceOffset ? 0f : mountPoint.surfaceOffset + template.surfaceOffset;
                FitEquipmentToMount(instance, position, surfaceNormal, effectiveSurfaceOffset + template.extraVerticalOffset, template);
                if (dropEquipmentToShipBelow)
                {
                    DropEquipmentToShipBelow(instance, ship.shipObject, template, effectiveSurfaceOffset + template.extraVerticalOffset);
                }
                if (autoShrinkEquipmentToFitMount)
                {
                    ShrinkEquipmentUntilSupported(instance, ship.shipObject, position, surfaceNormal, effectiveSurfaceOffset + template.extraVerticalOffset, template);
                }
                if (!IsContactOnSurface(instance, position.y, effectiveSurfaceOffset + template.extraVerticalOffset, template))
                {
                    DestroyGeneratedObject(instance);
                    continue;
                }

                if (IsPlacementAcceptable(instance, ship.shipObject, shipBounds, alreadyPlaced, template, true))
                {
                    if (!mountPoint.allowReuse)
                    {
                        usedMountPoints.Add(mountPoint.point);
                    }
                    return instance;
                }

                DestroyGeneratedObject(instance);
            }
        }

        return null;
    }

    private bool IsMountPointInsideShipArea(Vector3 position, Bounds shipBounds)
    {
        Bounds expandedBounds = shipBounds;
        expandedBounds.Expand(mountPointBoundsMargin);
        return expandedBounds.Contains(position);
    }

    private bool IsMountPointCompatible(EquipmentMountPoint mountPoint, int classID)
    {
        if (mountPoint == null || mountPoint.point == null) return false;
        return mountPoint.allowedClassIDs == null
            || mountPoint.allowedClassIDs.Count == 0
            || mountPoint.allowedClassIDs.Contains(classID);
    }

    private bool TrySnapMountToShipSurface(
        GameObject shipObject,
        Bounds shipBounds,
        Vector3 approximatePosition,
        out Vector3 point,
        out Vector3 normal)
    {
        point = approximatePosition;
        normal = Vector3.up;

        if (snapMountToClosestShipSurface && TryFindClosestShipSurfacePoint(shipObject, approximatePosition, out point, out normal))
        {
            return true;
        }

        if (TryFindVerticalShipSurfaceNear(shipObject, shipBounds, approximatePosition, out point, out normal))
        {
            return true;
        }

        return false;
    }

    private bool TryFindVerticalShipSurfaceNear(
        GameObject shipObject,
        Bounds shipBounds,
        Vector3 approximatePosition,
        out Vector3 point,
        out Vector3 normal)
    {
        point = approximatePosition;
        normal = Vector3.up;

        List<Vector3> samples = new List<Vector3> { approximatePosition };
        if (searchNearbyMountSurface && mountSnapSearchRadius > 0.001f)
        {
            float radius = mountSnapSearchRadius;
            samples.Add(approximatePosition + Vector3.right * radius);
            samples.Add(approximatePosition - Vector3.right * radius);
            samples.Add(approximatePosition + Vector3.forward * radius);
            samples.Add(approximatePosition - Vector3.forward * radius);
            samples.Add(approximatePosition + new Vector3(radius, 0f, radius));
            samples.Add(approximatePosition + new Vector3(radius, 0f, -radius));
            samples.Add(approximatePosition + new Vector3(-radius, 0f, radius));
            samples.Add(approximatePosition + new Vector3(-radius, 0f, -radius));
        }

        bool found = false;
        float bestScore = float.PositiveInfinity;
        foreach (Vector3 sample in samples)
        {
            Vector3 origin = new Vector3(
                sample.x,
                Mathf.Max(sample.y, shipBounds.max.y) + mountSnapRayHeight,
                sample.z
            );
            float maxDistance = mountSnapRayHeight + mountSnapRayDepth + shipBounds.size.y;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDistance);
            foreach (RaycastHit hit in hits)
            {
                if (!IsShipMeshSurfaceCollider(shipObject, hit.collider)) continue;
                Vector3 hitNormal = hit.normal.normalized;
                if (Vector3.Dot(hitNormal, Vector3.up) < minSurfaceUpDot) continue;

                Vector3 horizontalDelta = hit.point - approximatePosition;
                horizontalDelta.y = 0f;
                float heightScore = preferMountHeightWhenSnapping ? Mathf.Abs(hit.point.y - approximatePosition.y) : hit.distance * 0.01f;
                float score = horizontalDelta.sqrMagnitude + heightScore * 0.1f;
                if (score < bestScore)
                {
                    found = true;
                    bestScore = score;
                    point = hit.point;
                    normal = hitNormal;
                }
            }
        }

        return found;
    }

    private bool TryFindClosestShipSurfacePoint(GameObject shipObject, Vector3 approximatePosition, out Vector3 point, out Vector3 normal)
    {
        point = approximatePosition;
        normal = Vector3.up;
        if (shipObject == null) return false;

        Collider[] colliders = shipObject.GetComponentsInChildren<Collider>();
        float bestDistance = float.PositiveInfinity;
        Vector3 bestPoint = approximatePosition;
        foreach (Collider collider in colliders)
        {
            if (!IsShipMeshSurfaceCollider(shipObject, collider)) continue;
            Vector3 candidate = collider.ClosestPoint(approximatePosition);
            float distance = (candidate - approximatePosition).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestPoint = candidate;
            }
        }

        if (float.IsPositiveInfinity(bestDistance)) return false;

        point = bestPoint;
        Vector3 normalDirection = approximatePosition - bestPoint;
        if (normalDirection.sqrMagnitude > 0.0001f)
        {
            normal = normalDirection.normalized;
        }
        else
        {
            normal = Vector3.up;
        }

        if (Vector3.Dot(normal, Vector3.up) < 0f)
        {
            normal = -normal;
        }
        return true;
    }

    private Vector3 GetMountPosition(EquipmentMountPoint mountPoint, Vector3 snappedMountPoint)
    {
        if (preserveExactMountPointPositions)
        {
            return snappedMountPoint;
        }

        Vector2 randomCircle = Random.insideUnitCircle * mountPoint.randomRadius;
        Vector3 localOffset = new Vector3(randomCircle.x, 0f, randomCircle.y);
        localOffset += new Vector3(
            Random.Range(-mountPoint.localPositionJitter.x, mountPoint.localPositionJitter.x),
            Random.Range(-mountPoint.localPositionJitter.y, mountPoint.localPositionJitter.y),
            Random.Range(-mountPoint.localPositionJitter.z, mountPoint.localPositionJitter.z)
        );
        return snappedMountPoint + mountPoint.point.TransformDirection(localOffset);
    }

    private Quaternion GetMountRotation(EquipmentMountPoint mountPoint, EquipmentTemplate template, Vector3 surfaceNormal)
    {
        float yaw = mountPoint.yawOffset + template.yawOffset;
        if (mountPoint.randomYaw)
        {
            yaw += Random.Range(0f, 360f);
        }

        Vector3 targetUp = useSurfaceNormalForMountUp || !keepEquipmentUpright
            ? surfaceNormal.normalized
            : mountPoint.point.up;
        if (targetUp.sqrMagnitude < 0.001f)
        {
            targetUp = Vector3.up;
        }
        Vector3 targetForward = Vector3.ProjectOnPlane(mountPoint.point.forward, targetUp);
        if (targetForward.sqrMagnitude < 0.001f)
        {
            targetForward = Vector3.ProjectOnPlane(Vector3.forward, targetUp);
        }
        targetForward.Normalize();

        Quaternion axisAlignment = BuildAxisAlignment(
            template.modelUpAxis,
            template.modelForwardAxis,
            targetUp.normalized,
            targetForward
        );
        return Quaternion.AngleAxis(yaw, targetUp) * axisAlignment * Quaternion.Euler(template.rotationOffsetEuler);
    }

    private Quaternion BuildAxisAlignment(LocalAxis modelUpAxis, LocalAxis modelForwardAxis, Vector3 targetUp, Vector3 targetForward)
    {
        Vector3 localUp = AxisToVector(modelUpAxis);
        Vector3 localForward = AxisToVector(modelForwardAxis);

        if (Vector3.Cross(localUp, localForward).sqrMagnitude < 0.001f)
        {
            localForward = Vector3.forward;
        }

        Vector3 projectedLocalForward = Vector3.ProjectOnPlane(localForward, localUp);
        if (projectedLocalForward.sqrMagnitude < 0.001f)
        {
            projectedLocalForward = Vector3.forward;
        }
        projectedLocalForward.Normalize();

        Vector3 projectedTargetForward = Vector3.ProjectOnPlane(targetForward, targetUp);
        if (projectedTargetForward.sqrMagnitude < 0.001f)
        {
            projectedTargetForward = Vector3.ProjectOnPlane(Vector3.forward, targetUp);
        }
        projectedTargetForward.Normalize();

        Quaternion localBasis = Quaternion.LookRotation(projectedLocalForward, localUp);
        Quaternion targetBasis = Quaternion.LookRotation(projectedTargetForward, targetUp);
        return targetBasis * Quaternion.Inverse(localBasis);
    }

    private Vector3 AxisToVector(LocalAxis axis)
    {
        switch (axis)
        {
            case LocalAxis.NegativeY: return Vector3.down;
            case LocalAxis.PositiveX: return Vector3.right;
            case LocalAxis.NegativeX: return Vector3.left;
            case LocalAxis.PositiveZ: return Vector3.forward;
            case LocalAxis.NegativeZ: return Vector3.back;
            default: return Vector3.up;
        }
    }

    private bool TryFindSurfacePoint(GameObject shipObject, Bounds shipBounds, out Vector3 point, out Vector3 normal)
    {
        point = Vector3.zero;
        normal = Vector3.up;

        for (int attempt = 0; attempt < 20; attempt++)
        {
            float x = Random.Range(shipBounds.min.x, shipBounds.max.x);
            float z = Random.Range(shipBounds.min.z, shipBounds.max.z);
            Vector3 origin = new Vector3(x, shipBounds.max.y + rayHeight, z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, shipBounds.size.y + rayHeight * 2f);

            foreach (RaycastHit hit in hits.OrderBy(h => h.distance))
            {
                if (!IsShipMeshSurfaceCollider(shipObject, hit.collider)) continue;
                if (Vector3.Dot(hit.normal.normalized, Vector3.up) < minSurfaceUpDot) continue;

                point = hit.point;
                normal = hit.normal.normalized;
                return true;
            }
        }

        return false;
    }

    private bool IsPlacementAcceptable(
        GameObject instance,
        GameObject shipObject,
        Bounds shipBounds,
        List<PlacedEquipment> alreadyPlaced,
        EquipmentTemplate template,
        bool placedOnMountPoint)
    {
        Bounds instanceBounds = GetTotalBounds(instance);
        if (instanceBounds.size == Vector3.zero) return false;

        Bounds expandedShipBounds = shipBounds;
        expandedShipBounds.Expand(mountPointBoundsMargin);
        if (!expandedShipBounds.Contains(instanceBounds.center)) return false;
        if (requireShipSupportUnderEquipment)
        {
            bool supported = placedOnMountPoint && trustExactMountPointsForSupport
                ? HasShipSurfaceBelow(GetHorizontalAnchorPoint(instance, template), shipObject, instanceBounds)
                : HasEnoughShipSupportBelow(instance, shipObject, instanceBounds, template);
            if (!supported) return false;

            if (placedOnMountPoint && trustExactMountPointsForSupport && requireFootprintSupport && template != null && template.classID == 2)
            {
                if (!HasEnoughFootprintSupportBelow(shipObject, instanceBounds)) return false;
            }
        }

        foreach (PlacedEquipment placed in alreadyPlaced)
        {
            if (placed.instance == null) continue;

            Bounds otherBounds = GetTotalBounds(placed.instance);
            Vector3 delta = instanceBounds.center - otherBounds.center;
            delta.y = 0f;
            if (delta.magnitude < minDistanceBetweenEquipment) return false;
            if (avoidRendererBoundsOverlap && instanceBounds.Intersects(otherBounds)) return false;
        }

        return true;
    }

    private bool HasEnoughShipSupportBelow(GameObject instance, GameObject shipObject, Bounds instanceBounds, EquipmentTemplate template)
    {
        if (instance == null || shipObject == null) return false;

        Vector3 pivot = GetHorizontalAnchorPoint(instance, template);
        float radius = Mathf.Min(instanceBounds.extents.x, instanceBounds.extents.z) * supportRadiusRatio;
        List<Vector3> samples = new List<Vector3> { pivot };
        if (radius > 0.001f)
        {
            samples.Add(pivot + Vector3.right * radius);
            samples.Add(pivot - Vector3.right * radius);
            samples.Add(pivot + Vector3.forward * radius);
            samples.Add(pivot - Vector3.forward * radius);
        }

        int supported = 0;
        foreach (Vector3 sample in samples)
        {
            if (HasShipSurfaceBelow(sample, shipObject, instanceBounds))
            {
                supported++;
            }
        }

        float supportRatio = (float)supported / samples.Count;
        if (supportRatio < minSupportSampleRatio) return false;

        if (!requireFootprintSupport) return true;
        return HasEnoughFootprintSupportBelow(shipObject, instanceBounds);
    }

    private bool HasEnoughFootprintSupportBelow(GameObject shipObject, Bounds instanceBounds)
    {
        Vector3 center = instanceBounds.center;
        float extentX = instanceBounds.extents.x * footprintSupportExtentRatio;
        float extentZ = instanceBounds.extents.z * footprintSupportExtentRatio;

        List<Vector3> samples = new List<Vector3>();
        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = -1; iz <= 1; iz++)
            {
                samples.Add(new Vector3(center.x + extentX * ix, center.y, center.z + extentZ * iz));
            }
        }

        int supported = 0;
        foreach (Vector3 sample in samples)
        {
            if (HasShipSurfaceBelow(sample, shipObject, instanceBounds))
            {
                supported++;
            }
        }

        return (float)supported / samples.Count >= minFootprintSupportRatio;
    }

    private bool HasShipSurfaceBelow(Vector3 samplePoint, GameObject shipObject, Bounds instanceBounds)
    {
        Vector3 origin = new Vector3(samplePoint.x, instanceBounds.max.y + dropRayHeight, samplePoint.z);
        float maxDistance = instanceBounds.size.y + dropRayHeight + dropRayDepth;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDistance);
        foreach (RaycastHit hit in hits.OrderBy(h => h.distance))
        {
            if (!IsShipMeshSurfaceCollider(shipObject, hit.collider)) continue;
            if (Vector3.Dot(hit.normal.normalized, Vector3.up) < minSurfaceUpDot) continue;
            return true;
        }

        return false;
    }

    private void MoveBottomToSurface(GameObject instance, Vector3 surfacePoint, Vector3 normal, float surfaceOffset)
    {
        Bounds bounds = GetTotalBounds(instance);
        float yCorrection = surfacePoint.y - bounds.min.y;
        instance.transform.position += Vector3.up * yCorrection;
        instance.transform.position += normal.normalized * surfaceOffset;
    }

    private void FitEquipmentToMount(GameObject instance, Vector3 surfacePoint, Vector3 normal, float surfaceOffset, EquipmentTemplate template)
    {
        for (int i = 0; i < 3; i++)
        {
            Physics.SyncTransforms();
            if (!TryGetContactAnchor(instance, template, out Vector3 contactAnchor)) return;

            if (centerEquipmentOnMount)
            {
                Vector3 horizontalAnchor = centerHorizontalUsingObjectPivot
                    ? GetHorizontalAnchorPoint(instance, template)
                    : contactAnchor;
                Vector3 centerDelta = surfacePoint - horizontalAnchor;
                centerDelta.y = 0f;
                instance.transform.position += centerDelta;
            }

            Physics.SyncTransforms();
            if (!TryGetContactAnchor(instance, template, out contactAnchor)) return;
            float yCorrection = surfacePoint.y + surfaceOffset - contactAnchor.y;
            instance.transform.position += Vector3.up * yCorrection;

            if (lockHorizontalToMountPoint)
            {
                LockHorizontalAnchorToSurfacePoint(instance, surfacePoint, template);
            }
        }
    }

    private Vector3 GetHorizontalAnchorPoint(GameObject instance, EquipmentTemplate template)
    {
        if (autoTuneHorizontalAnchors && template != null && (template.classID == 1 || template.classID == 2))
        {
            if (TryGetContactAnchor(instance, template, out Vector3 contactAnchor))
            {
                return contactAnchor;
            }
        }

        Vector3 localOffset = template != null ? template.localHorizontalCenterOffset : Vector3.zero;
        return instance.transform.TransformPoint(localOffset);
    }

    private void LockHorizontalAnchorToSurfacePoint(GameObject instance, Vector3 surfacePoint, EquipmentTemplate template)
    {
        Vector3 horizontalAnchor = GetHorizontalAnchorPoint(instance, template);
        Vector3 correction = surfacePoint - horizontalAnchor;
        correction.y = 0f;
        instance.transform.position += correction;
    }

    private bool IsContactOnSurface(GameObject instance, float surfaceY, float surfaceOffset, EquipmentTemplate template)
    {
        Physics.SyncTransforms();
        if (!TryGetContactAnchor(instance, template, out Vector3 contactAnchor)) return false;
        return Mathf.Abs(contactAnchor.y - (surfaceY + surfaceOffset)) <= maxBottomSurfaceGap;
    }

    private bool DropEquipmentToShipBelow(GameObject instance, GameObject shipObject, EquipmentTemplate template, float surfaceOffset)
    {
        Physics.SyncTransforms();
        if (!TryGetContactAnchor(instance, template, out Vector3 contactAnchor)) return false;

        Vector3 horizontalAnchor = GetHorizontalAnchorPoint(instance, template);
        Vector3 origin = new Vector3(horizontalAnchor.x, contactAnchor.y + dropRayHeight, horizontalAnchor.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, dropRayHeight + dropRayDepth);
        foreach (RaycastHit hit in hits.OrderBy(h => h.distance))
        {
            if (!IsShipMeshSurfaceCollider(shipObject, hit.collider)) continue;
            if (Vector3.Dot(hit.normal.normalized, Vector3.up) < minSurfaceUpDot) continue;

            float yCorrection = hit.point.y + surfaceOffset - contactAnchor.y;
            instance.transform.position += Vector3.up * yCorrection;
            return true;
        }

        return false;
    }

    private void ShrinkEquipmentUntilSupported(
        GameObject instance,
        GameObject shipObject,
        Vector3 surfacePoint,
        Vector3 surfaceNormal,
        float surfaceOffset,
        EquipmentTemplate template)
    {
        if (instance == null || shipObject == null) return;
        if (!requireFootprintSupport) return;

        Vector3 originalScale = instance.transform.localScale;
        float factor = 1f;
        for (int i = 0; i < 8; i++)
        {
            Physics.SyncTransforms();
            Bounds bounds = GetTotalBounds(instance);
            if (bounds.size != Vector3.zero && HasEnoughFootprintSupportBelow(shipObject, bounds))
            {
                return;
            }

            factor *= autoFitScaleStep;
            if (factor < minAutoFitScaleFactor)
            {
                return;
            }

            instance.transform.localScale = originalScale * factor;
            FitEquipmentToMount(instance, surfacePoint, surfaceNormal, surfaceOffset, template);
            if (dropEquipmentToShipBelow)
            {
                DropEquipmentToShipBelow(instance, shipObject, template, surfaceOffset);
            }
        }
    }

    private bool TryGetContactAnchor(GameObject instance, EquipmentTemplate template, out Vector3 contactAnchor)
    {
        contactAnchor = Vector3.zero;
        if (instance == null) return false;

        ContactAnchorMode mode = forceRendererBottomContact || template == null
            ? ContactAnchorMode.BoundsBottom
            : template.contactAnchorMode;

        if (mode == ContactAnchorMode.Pivot)
        {
            Vector3 localOffset = template != null ? template.localContactOffset : Vector3.zero;
            contactAnchor = instance.transform.TransformPoint(localOffset);
            return true;
        }

        if (mode == ContactAnchorMode.BoundsBottom)
        {
            return TryGetBoundsBottomAnchor(instance, template, out contactAnchor);
        }

        List<Vector3> points = CollectMeshWorldVertices(instance);
        if (points.Count == 0)
        {
            return TryGetBoundsBottomAnchor(instance, template, out contactAnchor);
        }

        points.Sort((a, b) => a.y.CompareTo(b.y));
        int index = Mathf.Clamp(Mathf.RoundToInt((points.Count - 1) * template.contactHeightPercentile), 0, points.Count - 1);
        float contactY = points[index].y;

        Bounds boundsForBand = GetTotalBounds(instance);
        float bandTop = contactY + Mathf.Max(0.001f, boundsForBand.size.y * template.contactBandRatio);
        List<Vector3> bandPoints = points.Where(p => p.y <= bandTop).ToList();
        if (bandPoints.Count == 0)
        {
            bandPoints = new List<Vector3> { points[index] };
        }

        float x = 0f;
        float z = 0f;
        foreach (Vector3 point in bandPoints)
        {
            x += point.x;
            z += point.z;
        }
        x /= bandPoints.Count;
        z /= bandPoints.Count;
        contactAnchor = new Vector3(x, contactY, z);
        if (template != null)
        {
            contactAnchor += instance.transform.TransformVector(template.localContactOffset);
        }
        return true;
    }

    private void ApplySpawnedEquipmentVisibilityMaterial(GameObject instance)
    {
        if (!tintSpawnedEquipmentForVisibility || instance == null) return;
        if (!ColorUtility.TryParseHtmlString(spawnedEquipmentColorHex, out Color color)) return;

        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
        {
            if (renderer == null || renderer is ParticleSystemRenderer || renderer is TrailRenderer) continue;
            Material[] materials = renderer.materials;
            foreach (Material material in materials)
            {
                if (material == null) continue;
                if (material.HasProperty("_BaseColor"))
                {
                    material.SetColor("_BaseColor", color);
                }
                else if (material.HasProperty("_Color"))
                {
                    material.SetColor("_Color", color);
                }
            }
        }
    }

    private bool TryGetBoundsBottomAnchor(GameObject instance, EquipmentTemplate template, out Vector3 contactAnchor)
    {
        contactAnchor = Vector3.zero;
        Bounds bounds = GetTotalBounds(instance);
        if (bounds.size == Vector3.zero) return false;

        float contactY = bounds.min.y + bounds.size.y * ResolveBoundsContactPercentile(template);
        contactAnchor = new Vector3(bounds.center.x, contactY, bounds.center.z);
        if (template != null)
        {
            contactAnchor += instance.transform.TransformVector(template.localContactOffset);
        }
        return true;
    }

    private float ResolveBoundsContactPercentile(EquipmentTemplate template)
    {
        if (template == null) return 0f;
        return Mathf.Clamp(template.contactHeightPercentile, 0f, 0.9f);
    }

    private List<Vector3> CollectMeshWorldVertices(GameObject obj)
    {
        List<Vector3> points = new List<Vector3>();
        foreach (MeshFilter meshFilter in obj.GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter == null || meshFilter.sharedMesh == null) continue;
            Vector3[] sampledVertices = GetSampledMeshVertices(meshFilter.sharedMesh);
            if (sampledVertices.Length == 0) continue;

            foreach (Vector3 vertex in sampledVertices)
            {
                points.Add(meshFilter.transform.TransformPoint(vertex));
                if (points.Count >= MaxContactMeshSamplesTotal)
                {
                    return points;
                }
            }
        }
        return points;
    }

    private Vector3[] GetSampledMeshVertices(Mesh mesh)
    {
        if (mesh == null) return new Vector3[0];
        if (meshSampleCache.TryGetValue(mesh, out Vector3[] cachedVertices)) return cachedVertices;
        if (!mesh.isReadable)
        {
            meshSampleCache[mesh] = new Vector3[0];
            return meshSampleCache[mesh];
        }

        try
        {
            Vector3[] vertices = mesh.vertices;
            int step = Mathf.Max(1, Mathf.CeilToInt(vertices.Length / (float)MaxContactMeshSamplesPerMesh));
            List<Vector3> samples = new List<Vector3>();
            for (int i = 0; i < vertices.Length; i += step)
            {
                samples.Add(vertices[i]);
            }

            meshSampleCache[mesh] = samples.ToArray();
            return meshSampleCache[mesh];
        }
        catch (UnityException)
        {
            meshSampleCache[mesh] = new Vector3[0];
            return meshSampleCache[mesh];
        }
    }

    private void FrameCamera(ShipTarget ship, Bounds shipBounds, int shipIndex, int imageIndex)
    {
        Vector3 center = shipBounds.center + ship.cameraCenterOffset;
        float baseSize = Mathf.Max(shipBounds.size.x, shipBounds.size.y, shipBounds.size.z);
        float yawPreset = yawPresets.Length > 0 ? yawPresets[(imageIndex + shipIndex) % yawPresets.Length] : Random.Range(0f, 360f);
        float yaw = yawPreset + modelYawCompensation + ship.cameraYawOffset + Random.Range(-yawJitter, yawJitter);
        float pitch = Random.Range(minPitch, maxPitch);
        Quaternion cameraRotation = Quaternion.Euler(pitch, yaw, 0f);

        float distance = baseSize * 3.2f;
        for (int step = 0; step < 70; step++)
        {
            cam.transform.position = center - cameraRotation * Vector3.forward * distance;
            cam.transform.LookAt(center);

            Rect box = GetScreenBoundingBox(ship.shipObject);
            float fill = Mathf.Max(box.width / CurrentOutputWidth(), box.height / CurrentOutputHeight());
            if (fill >= screenFillPercentage)
            {
                distance *= 1.08f;
                cam.transform.position = center - cameraRotation * Vector3.forward * distance;
                cam.transform.LookAt(center);
                return;
            }
            distance *= 0.94f;
        }
    }

    private void EnsureMinimumVisibleEquipmentSize(List<PlacedEquipment> placed, GameObject shipObject)
    {
        if (!autoScaleSmallEquipmentForVisibility || placed == null || shipObject == null) return;

        float outputWidth = CurrentOutputWidth();
        float outputHeight = CurrentOutputHeight();
        foreach (PlacedEquipment item in placed)
        {
            if (item == null || item.instance == null) continue;

            OptimizeYawForVisibleSilhouette(item, shipObject);

            float targetFraction = ResolveMinVisibleBoxFraction(item.classID);
            if (targetFraction <= 0f) continue;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                Rect box = GetScreenBoundingBox(item.instance);
                float widthFraction = box.width / outputWidth;
                float heightFraction = box.height / outputHeight;
                float visibleFraction = Mathf.Sqrt(Mathf.Max(0.000001f, widthFraction * heightFraction));
                if (visibleFraction >= targetFraction) break;
                if (item.visibilityScaleMultiplier >= maxVisibilityScaleMultiplier) break;

                float requiredFactor = targetFraction / Mathf.Max(visibleFraction, 0.000001f);
                float stepFactor = Mathf.Min(visibilityScaleStep, requiredFactor);
                stepFactor = Mathf.Min(stepFactor, maxVisibilityScaleMultiplier / item.visibilityScaleMultiplier);
                if (stepFactor <= 1.001f) break;

                item.instance.transform.localScale *= stepFactor;
                item.visibilityScaleMultiplier *= stepFactor;
                Physics.SyncTransforms();
                DropEquipmentToShipBelow(item.instance, shipObject, item.template, ResolveEffectiveSurfaceOffset(item.template));
                Physics.SyncTransforms();
            }
        }
    }

    private void OptimizeYawForVisibleSilhouette(PlacedEquipment item, GameObject shipObject)
    {
        if (!optimizeAnaTopYawForCamera || item == null || item.instance == null || item.template == null) return;
        if (item.classID != 0) return;

        Quaternion originalRotation = item.instance.transform.rotation;
        Vector3 axis = originalRotation * AxisToVector(item.template.modelUpAxis);
        if (axis.sqrMagnitude < 0.001f) axis = Vector3.up;
        axis.Normalize();

        Quaternion bestRotation = originalRotation;
        float bestScore = float.NegativeInfinity;
        for (int angle = 0; angle < 360; angle += 30)
        {
            item.instance.transform.rotation = Quaternion.AngleAxis(angle, axis) * originalRotation;
            Physics.SyncTransforms();
            DropEquipmentToShipBelow(item.instance, shipObject, item.template, ResolveEffectiveSurfaceOffset(item.template));
            Physics.SyncTransforms();

            Rect box = GetScreenBoundingBox(item.instance);
            float area = box.width * box.height;
            float longSide = Mathf.Max(box.width, box.height);
            float shortSide = Mathf.Max(1f, Mathf.Min(box.width, box.height));
            float aspectBalance = Mathf.Min(longSide / shortSide, 4f);
            float score = area + longSide * 8f + aspectBalance * 20f;
            if (score > bestScore)
            {
                bestScore = score;
                bestRotation = item.instance.transform.rotation;
            }
        }

        item.instance.transform.rotation = bestRotation;
        Physics.SyncTransforms();
        DropEquipmentToShipBelow(item.instance, shipObject, item.template, ResolveEffectiveSurfaceOffset(item.template));
        Physics.SyncTransforms();
    }

    private float ResolveMinVisibleBoxFraction(int classID)
    {
        if (classID == 0) return anaTopMinVisibleBoxFraction;
        if (classID == 1) return vlsMinVisibleBoxFraction;
        if (classID == 2) return ciwsMinVisibleBoxFraction;
        return vlsMinVisibleBoxFraction;
    }

    private float ResolveEffectiveSurfaceOffset(EquipmentTemplate template)
    {
        return (forceZeroSurfaceOffset ? 0f : (template != null ? template.surfaceOffset : 0f))
            + (template != null ? template.extraVerticalOffset : 0f);
    }

    private string BuildYoloLabels(List<PlacedEquipment> placed)
    {
        List<string> lines = new List<string>();
        CultureInfo culture = CultureInfo.InvariantCulture;
        float outputWidth = CurrentOutputWidth();
        float outputHeight = CurrentOutputHeight();

        foreach (PlacedEquipment item in placed)
        {
            if (item.instance == null) continue;

            Rect box = GetScreenBoundingBox(item.instance);
            if (box.width < 6f || box.height < 6f) continue;
            if (box.xMax <= 0f || box.yMax <= 0f || box.xMin >= outputWidth || box.yMin >= outputHeight) continue;

            float x = (box.xMin + box.width / 2f) / outputWidth;
            float y = (outputHeight - (box.yMin + box.height / 2f)) / outputHeight;
            float w = box.width / outputWidth;
            float h = box.height / outputHeight;
            lines.Add(string.Format(culture, "{0} {1:F6} {2:F6} {3:F6} {4:F6}", item.classID, x, y, w, h));
        }

        return string.Join("\n", lines);
    }

    private Rect GetScreenBoundingBox(GameObject obj)
    {
        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Rect(0f, 0f, 0f, 0f);

        float outputWidth = CurrentOutputWidth();
        float outputHeight = CurrentOutputHeight();
        float minX = outputWidth;
        float minY = outputHeight;
        float maxX = 0f;
        float maxY = 0f;
        bool foundAny = false;

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer) continue;

            Bounds b = renderer.bounds;
            Vector3 min = b.min;
            Vector3 max = b.max;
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
                Vector3 viewport = cam.WorldToViewportPoint(corner);
                if (viewport.z <= 0f) continue;

                float x = viewport.x * outputWidth;
                float y = viewport.y * outputHeight;
                minX = Mathf.Min(minX, x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x);
                maxY = Mathf.Max(maxY, y);
                foundAny = true;
            }
        }

        if (!foundAny) return new Rect(0f, 0f, 0f, 0f);

        minX = Mathf.Clamp(minX, 0f, outputWidth);
        maxX = Mathf.Clamp(maxX, 0f, outputWidth);
        minY = Mathf.Clamp(minY, 0f, outputHeight);
        maxY = Mathf.Clamp(maxY, 0f, outputHeight);
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    private int CurrentOutputWidth()
    {
        if (cam != null && cam.targetTexture != null) return cam.targetTexture.width;
        return captureWidth;
    }

    private int CurrentOutputHeight()
    {
        if (cam != null && cam.targetTexture != null) return cam.targetTexture.height;
        return captureHeight;
    }

    private RenderTexture RenderCameraToTexture()
    {
        RenderTexture renderTexture = new RenderTexture(captureWidth, captureHeight, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = renderTexture;
        cam.Render();
        return renderTexture;
    }

    private void SaveRenderTexturePng(RenderTexture renderTexture, string imagePath)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = renderTexture;
        Texture2D texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0f, 0f, renderTexture.width, renderTexture.height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(imagePath, texture.EncodeToPNG());
        RenderTexture.active = previous;
        DestroyImmediate(texture);
    }

    private void ReleaseRenderTexture(RenderTexture renderTexture)
    {
        if (cam != null && cam.targetTexture == renderTexture)
        {
            cam.targetTexture = null;
        }
        if (renderTexture == null) return;
        renderTexture.Release();
        DestroyImmediate(renderTexture);
    }

    private Bounds GetTotalBounds(GameObject obj)
    {
        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
        Bounds bounds = new Bounds(obj.transform.position, Vector3.zero);
        bool found = false;

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer) continue;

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

        return found ? bounds : new Bounds(Vector3.zero, Vector3.zero);
    }

    private Vector3 ResolveScale(ShipTarget ship, EquipmentTemplate template)
    {
        if (ship == null || ship.scaleOverrides == null) return template.localScale;

        foreach (EquipmentScaleOverride scaleOverride in ship.scaleOverrides)
        {
            if (scaleOverride == null) continue;
            if (scaleOverride.equipmentPrefabOrSceneObject == template.prefabOrSceneObject)
            {
                return scaleOverride.localScale;
            }
        }

        return template.localScale;
    }

    private void EnsureColliders(GameObject shipObject)
    {
        if (shipObject == null) return;
        foreach (MeshFilter meshFilter in shipObject.GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter == null || meshFilter.sharedMesh == null) continue;
            if (meshFilter.GetComponent<MeshCollider>() != null) continue;

            MeshCollider meshCollider = meshFilter.gameObject.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = meshFilter.sharedMesh;
            meshCollider.convex = false;
        }
    }

    private bool IsShipMeshSurfaceCollider(GameObject shipObject, Collider collider)
    {
        if (shipObject == null || collider == null || !collider.enabled) return false;
        if (!collider.transform.IsChildOf(shipObject.transform) && collider.gameObject != shipObject) return false;
        return collider is MeshCollider;
    }

    private void PrepareDatasetFolders()
    {
        datasetRoot = Path.Combine(Application.dataPath, "..", datasetFolderName);
        if (clearOutputFolderOnStart && Directory.Exists(datasetRoot))
        {
            Directory.Delete(datasetRoot, true);
        }

        trainImagesPath = Path.Combine(datasetRoot, "train", "images");
        trainLabelsPath = Path.Combine(datasetRoot, "train", "labels");
        validImagesPath = Path.Combine(datasetRoot, "valid", "images");
        validLabelsPath = Path.Combine(datasetRoot, "valid", "labels");

        Directory.CreateDirectory(trainImagesPath);
        Directory.CreateDirectory(trainLabelsPath);
        Directory.CreateDirectory(validImagesPath);
        Directory.CreateDirectory(validLabelsPath);
    }

    private void WriteDataYaml()
    {
        List<string> lines = new List<string>
        {
            "path: " + datasetRoot.Replace("\\", "/"),
            "train: ./train/images",
            "val: ./valid/images",
            "nc: " + equipmentTemplates.Where(t => t != null).Select(t => t.classID).Distinct().Count(),
            "names:"
        };

        foreach (EquipmentTemplate template in equipmentTemplates.Where(t => t != null).OrderBy(t => t.classID))
        {
            lines.Add("  " + template.classID + ": " + template.className);
        }

        File.WriteAllText(Path.Combine(datasetRoot, "data.yaml"), string.Join("\n", lines));
    }

    private void HideEquipmentTemplates()
    {
        if (equipmentTemplates == null) return;

        foreach (EquipmentTemplate template in equipmentTemplates)
        {
            if (template == null) continue;
            if (template.prefabOrSceneObject != null && template.prefabOrSceneObject.scene.IsValid())
            {
                template.prefabOrSceneObject.SetActive(false);
            }
        }
    }

    private void HideLooseSceneEquipmentObjects()
    {
        HashSet<GameObject> shipRoots = new HashSet<GameObject>();
        if (ships != null)
        {
            foreach (ShipTarget ship in ships)
            {
                if (ship == null || ship.shipObject == null) continue;
                shipRoots.Add(ship.shipObject.transform.root.gameObject);
            }
        }

        HashSet<GameObject> templateRoots = new HashSet<GameObject>();
        if (equipmentTemplates != null)
        {
            foreach (EquipmentTemplate template in equipmentTemplates)
            {
                if (template == null || template.prefabOrSceneObject == null) continue;
                if (!template.prefabOrSceneObject.scene.IsValid()) continue;
                templateRoots.Add(template.prefabOrSceneObject.transform.root.gameObject);
            }
        }

        foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (renderer == null) continue;
            GameObject root = renderer.transform.root.gameObject;
            if (root == null || shipRoots.Contains(root)) continue;

            if (templateRoots.Contains(root) || root.name.StartsWith("Meshy_AI_"))
            {
                root.SetActive(false);
            }
        }
    }

    private void NormalizeTemplateContactAnchors()
    {
        if (!autoTuneContactAnchors || equipmentTemplates == null) return;

        forceRendererBottomContact = false;

        foreach (EquipmentTemplate template in equipmentTemplates)
        {
            if (template == null) continue;

            template.localContactOffset = Vector3.zero;

            if (template.classID == 0)
            {
                template.contactAnchorMode = ContactAnchorMode.BoundsBottom;
                template.contactHeightPercentile = 0.02f;
                template.contactBandRatio = 0.20f;
            }
            else if (template.classID == 1)
            {
                template.contactAnchorMode = ContactAnchorMode.MeshPercentile;
                template.contactHeightPercentile = 0.12f;
                template.contactBandRatio = 0.30f;
            }
            else if (template.classID == 2)
            {
                template.contactAnchorMode = ContactAnchorMode.MeshPercentile;
                template.contactHeightPercentile = 0.18f;
                template.contactBandRatio = 0.35f;
            }
            else
            {
                template.contactAnchorMode = ContactAnchorMode.MeshPercentile;
                template.contactHeightPercentile = 0.12f;
            }
        }
    }

    private void NormalizeRuntimeSettings()
    {
#if UNITY_EDITOR
        EnsureTemplateMeshesReadable();
#endif
        NormalizeTemplateContactAnchors();

        minSurfaceUpDot = Mathf.Max(minSurfaceUpDot, 0.75f);
        if (useTotalEquipmentCountPerImage)
        {
            minEquipmentPerImage = Mathf.Max(1, minEquipmentPerImage);
            maxEquipmentPerImage = Mathf.Max(2, maxEquipmentPerImage);
        }
        useSurfaceNormalForMountUp = true;
        skipCiwsOnVerySmallShips = false;
        if (useMountPointsWhenAvailable && preserveExactMountPointPositions)
        {
            minDistanceBetweenEquipment = Mathf.Min(minDistanceBetweenEquipment, 0.05f);
            avoidRendererBoundsOverlap = false;
        }

        if (useStableEquipmentCameraAngles)
        {
            minPitch = Mathf.Max(minPitch, 48f);
            maxPitch = Mathf.Max(maxPitch, minPitch + 10f);
        }
    }

#if UNITY_EDITOR
    private void EnsureTemplateMeshesReadable()
    {
        if (Application.isPlaying || equipmentTemplates == null) return;

        bool changed = false;
        HashSet<string> touchedPaths = new HashSet<string>();
        foreach (EquipmentTemplate template in equipmentTemplates)
        {
            if (template == null || template.prefabOrSceneObject == null) continue;
            foreach (MeshFilter meshFilter in template.prefabOrSceneObject.GetComponentsInChildren<MeshFilter>(true))
            {
                if (meshFilter == null || meshFilter.sharedMesh == null) continue;
                string assetPath = UnityEditor.AssetDatabase.GetAssetPath(meshFilter.sharedMesh);
                if (string.IsNullOrWhiteSpace(assetPath) || touchedPaths.Contains(assetPath)) continue;

                touchedPaths.Add(assetPath);
                UnityEditor.ModelImporter importer = UnityEditor.AssetImporter.GetAtPath(assetPath) as UnityEditor.ModelImporter;
                if (importer == null || importer.isReadable) continue;

                importer.isReadable = true;
                importer.SaveAndReimport();
                changed = true;
            }
        }

        if (changed)
        {
            UnityEditor.AssetDatabase.SaveAssets();
            UnityEditor.AssetDatabase.Refresh();
        }
    }
#endif

    private void ConfigureLighting()
    {
        if (!configureLighting) return;

        if (directionalLight == null)
        {
            directionalLight = FindFirstObjectByType<Light>();
        }

        if (directionalLight != null)
        {
            directionalLight.transform.rotation = Quaternion.Euler(directionalLightEuler);
            directionalLight.intensity = directionalLightIntensity;
            directionalLight.color = Color.white;
            directionalLight.shadows = LightShadows.Soft;
            directionalLight.shadowStrength = shadowStrength;
        }

        if (ColorUtility.TryParseHtmlString(ambientColorHex, out Color ambientColor))
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambientColor;
        }
    }

    private void ClearSpawnedEquipment()
    {
        foreach (GameObject obj in spawnedEquipment)
        {
            DestroyGeneratedObject(obj);
        }
        spawnedEquipment.Clear();
    }

    private void DestroyGeneratedObject(GameObject obj)
    {
        if (obj == null) return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            DestroyImmediate(obj);
            return;
        }
#endif
        Destroy(obj);
    }

    private bool IsValidSample(int index)
    {
        if (validRatio <= 0f) return false;
        int interval = Mathf.Max(1, Mathf.RoundToInt(1f / validRatio));
        return index % interval == 0;
    }

    private string FileBaseName(ShipTarget ship, int imageIndex)
    {
        string shipName = ship.shipObject != null ? ship.shipObject.name.Replace(" ", "_") : "ship";
        return string.Format("{0}_{1:000000}", shipName, globalImageIndex);
    }

    private Camera ResolveCamera()
    {
        if (targetCamera != null) return targetCamera;
        Camera componentCamera = GetComponent<Camera>();
        if (componentCamera != null) return componentCamera;
        if (Camera.main != null) return Camera.main;
        return FindFirstObjectByType<Camera>();
    }

    private void StopPlayMode()
    {
#if UNITY_EDITOR
        if (stopPlayModeRequested) return;
        stopPlayModeRequested = true;
        UnityEditor.Selection.activeObject = null;
        UnityEditor.Selection.objects = new UnityEngine.Object[0];
        UnityEditor.ActiveEditorTracker.sharedTracker.ForceRebuild();
        UnityEditor.EditorApplication.delayCall += () =>
        {
            UnityEditor.Selection.activeObject = null;
            if (UnityEditor.EditorApplication.isPlaying)
            {
                UnityEditor.EditorApplication.isPlaying = false;
            }
        };
#endif
    }

    private class PlacedEquipment
    {
        public GameObject instance;
        public EquipmentTemplate template;
        public int classID;
        public string className;
        public float visibilityScaleMultiplier = 1f;
    }

    private void OnDrawGizmosSelected()
    {
        if (ships == null) return;

        foreach (ShipTarget ship in ships)
        {
            if (ship == null || ship.shipObject == null || ship.mountPoints == null) continue;

            foreach (EquipmentMountPoint mountPoint in ship.mountPoints)
            {
                if (mountPoint == null || mountPoint.point == null) continue;

                Gizmos.color = MountPointColor(mountPoint);
                Gizmos.DrawSphere(mountPoint.point.position, HandleSize(mountPoint.point.position) * 0.06f);
                Gizmos.DrawLine(mountPoint.point.position, mountPoint.point.position + mountPoint.point.up * HandleSize(mountPoint.point.position) * 0.35f);

                if (mountPoint.randomRadius > 0f)
                {
                    DrawGizmoCircle(mountPoint.point.position, mountPoint.point.up, mountPoint.randomRadius);
                }
            }
        }
    }

    private Color MountPointColor(EquipmentMountPoint mountPoint)
    {
        if (mountPoint.allowedClassIDs == null || mountPoint.allowedClassIDs.Count == 0) return Color.white;
        if (mountPoint.allowedClassIDs.Contains(0)) return new Color(1f, 0.65f, 0.05f);
        if (mountPoint.allowedClassIDs.Contains(1)) return Color.green;
        if (mountPoint.allowedClassIDs.Contains(2)) return Color.magenta;
        return Color.cyan;
    }

    private float HandleSize(Vector3 position)
    {
        Camera sceneCamera = Camera.current;
        if (sceneCamera == null) return 1f;
        return Mathf.Max(0.5f, Vector3.Distance(sceneCamera.transform.position, position) * 0.03f);
    }

    private void DrawGizmoCircle(Vector3 center, Vector3 normal, float radius)
    {
        Vector3 tangent = Vector3.Cross(normal.normalized, Vector3.forward);
        if (tangent.sqrMagnitude < 0.001f)
        {
            tangent = Vector3.Cross(normal.normalized, Vector3.right);
        }
        tangent.Normalize();
        Vector3 bitangent = Vector3.Cross(normal.normalized, tangent).normalized;

        Vector3 previous = center + tangent * radius;
        for (int i = 1; i <= 32; i++)
        {
            float angle = Mathf.PI * 2f * i / 32f;
            Vector3 next = center + (Mathf.Cos(angle) * tangent + Mathf.Sin(angle) * bitangent) * radius;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }
}
