using UnityEngine;

public class ThrowAnalysisManager : MonoBehaviour
{
    [SerializeField]
    private CsvThrowLoader loader;

    [SerializeField]
    private ThrowVisualizer visualizer;

    [SerializeField]
    private bool loadOnStart = true;

    private ThrowData currentData;

    private void Start()
    {
        if (loadOnStart)
            LoadAndDraw();
    }

    [ContextMenu("Load And Draw")]
    public void LoadAndDraw()
    {
        if (loader == null)
        {
            Debug.LogError(
                "[Analysis Manager] CsvThrowLoader가 없습니다."
            );

            return;
        }

        if (visualizer == null)
        {
            Debug.LogError(
                "[Analysis Manager] ThrowVisualizer가 없습니다."
            );

            return;
        }

        currentData = loader.Load();

        if (currentData == null)
            return;

        visualizer.Draw(currentData);

        Debug.Log(
            $"[Analysis Manager]\n" +
            $"File: {currentData.SourcePath}\n" +
            $"Samples: {currentData.Samples.Count}"
        );
    }

    public ThrowData GetCurrentData()
    {
        return currentData;
    }
}