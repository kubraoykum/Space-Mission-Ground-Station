using UnityEngine;

public class WireframeCube : MonoBehaviour
{
    public float size = 1.2f;
    public float lineWidth = 0.004f;
    public Material lineMaterial;

    private void Start()
    {
        CreateCube();
    }

    void CreateCube()
    {
        Vector3[] p = new Vector3[8];

        float s = size / 2f;

        p[0] = new Vector3(-s, -s, -s);
        p[1] = new Vector3(s, -s, -s);
        p[2] = new Vector3(s, s, -s);
        p[3] = new Vector3(-s, s, -s);

        p[4] = new Vector3(-s, -s, s);
        p[5] = new Vector3(s, -s, s);
        p[6] = new Vector3(s, s, s);
        p[7] = new Vector3(-s, s, s);

        DrawEdge("E1", p[0], p[1]);
        DrawEdge("E2", p[1], p[2]);
        DrawEdge("E3", p[2], p[3]);
        DrawEdge("E4", p[3], p[0]);

        DrawEdge("E5", p[4], p[5]);
        DrawEdge("E6", p[5], p[6]);
        DrawEdge("E7", p[6], p[7]);
        DrawEdge("E8", p[7], p[4]);

        DrawEdge("E9", p[0], p[4]);
        DrawEdge("E10", p[1], p[5]);
        DrawEdge("E11", p[2], p[6]);
        DrawEdge("E12", p[3], p[7]);
    }

    void DrawEdge(string name, Vector3 start, Vector3 end)
    {
        GameObject lineObj = new GameObject(name);
        lineObj.transform.parent = transform;

        LineRenderer lr = lineObj.AddComponent<LineRenderer>();

        if (lineMaterial == null)
        {
            lr.material = new Material(Shader.Find("Sprites/Default"));
        }
        else
        {
            lr.material = lineMaterial;
        }

        lr.useWorldSpace = false;
        lr.positionCount = 2;
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);

        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;

        lr.startColor = Color.gray;
        lr.endColor = Color.gray;
    }
}