using UnityEngine;

public class Grid3D : MonoBehaviour
{
    [Header("Grid Settings")]
    public int gridSize = 10;
    public float spacing = 0.25f;
    public float lineWidth = 0.005f;

    [Header("Grid Position")]
    public float zOffset = 0.15f;

    private void Start()
    {
        CreateGrid();
    }

    private void CreateGrid()
    {
        for (int i = -gridSize; i <= gridSize; i++)
        {
            float offset = i * spacing;

            CreateLine(
                new Vector3(-gridSize * spacing, offset, zOffset),
                new Vector3(gridSize * spacing, offset, zOffset)
            );

            CreateLine(
                new Vector3(offset, -gridSize * spacing, zOffset),
                new Vector3(offset, gridSize * spacing, zOffset)
            );
        }
    }

    private void CreateLine(Vector3 start, Vector3 end)
    {
        GameObject lineObject = new GameObject("GridLine");
        lineObject.transform.SetParent(transform);

        LineRenderer lineRenderer = lineObject.AddComponent<LineRenderer>();

        lineRenderer.positionCount = 2;
        lineRenderer.SetPosition(0, start);
        lineRenderer.SetPosition(1, end);

        lineRenderer.startWidth = lineWidth;
        lineRenderer.endWidth = lineWidth;

        Material lineMaterial =
            new Material(Shader.Find("Sprites/Default"));

        lineMaterial.color = new Color(
            0.55f,
            0.58f,
            0.62f,
            0.45f
        );

        lineRenderer.material = lineMaterial;
        lineRenderer.useWorldSpace = false;
    }
}