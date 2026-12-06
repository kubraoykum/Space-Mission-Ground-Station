using UnityEngine;

public class SatelliteRotation3D : MonoBehaviour
{
    [Header("Telemetry")]
    public float pitch;
    public float roll;
    public float yaw;

    [Header("Rotation Speed")]
    public float smoothSpeed = 5f;

    void Update()
    {
        Quaternion targetRotation =
            Quaternion.Euler(
                pitch,
                yaw,
                -roll);

        transform.rotation =
            Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                smoothSpeed * Time.deltaTime);
    }
}