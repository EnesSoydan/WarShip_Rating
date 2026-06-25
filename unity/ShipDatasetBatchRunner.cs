using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ShipDatasetBatchRunner
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const int TargetTrainImages = 999;

    public static void Run()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        ShipEquipmentDatasetGenerator generator = UnityEngine.Object.FindFirstObjectByType<ShipEquipmentDatasetGenerator>();
        if (generator == null)
        {
            Debug.LogError("ShipDatasetBatchRunner: ShipEquipmentDatasetGenerator bulunamadi.");
            EditorApplication.Exit(2);
            return;
        }

        generator.datasetFolderName = "Demo_Test_Gorselleri";
        generator.imagesPerShip = 5;
        generator.validRatio = 0f;
        generator.clearOutputFolderOnStart = true;
        generator.delayBetweenShots = 0.02f;
        generator.screenFillPercentage = 0.90f;
        generator.minPitch = 34f;
        generator.maxPitch = 54f;
        generator.cameraFov = 50f;
        generator.useTotalEquipmentCountPerImage = true;
        generator.minEquipmentPerImage = 2;
        generator.maxEquipmentPerImage = 2;
        generator.preferClassDiversity = true;
        generator.balanceFirstEquipmentClassAcrossImages = true;
        generator.autoScaleSmallEquipmentForVisibility = true;
        generator.anaTopMinVisibleBoxFraction = 0.060f;
        generator.vlsMinVisibleBoxFraction = 0.070f;
        generator.ciwsMinVisibleBoxFraction = 0.055f;
        generator.maxVisibilityScaleMultiplier = 2.4f;
        generator.requireShipSupportUnderEquipment = true;
        generator.requireFootprintSupport = true;
        generator.supportRadiusRatio = 0.5f;
        generator.minSupportSampleRatio = 0.8f;
        generator.footprintSupportExtentRatio = 0.9f;
        generator.minFootprintSupportRatio = 1.0f;

        Debug.Log("ShipDatasetBatchRunner: Demo test uretimi basladi.");
        generator.GenerateDatasetEditorBatch(TargetTrainImages);
        Debug.Log("ShipDatasetBatchRunner: Demo test uretimi bitti.");
        EditorApplication.Exit(0);
    }
}
