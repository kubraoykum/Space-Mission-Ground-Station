using UnityEngine;

public class SatelliteRotation2D : MonoBehaviour
{
    [Range(-180f, 180f)]
    public float gyroAngle = 0f;

    public float rotationSpeed = 5f;

    private float currentAngle;

    private void Update()
    {
        currentAngle = Mathf.LerpAngle(
            currentAngle,
            gyroAngle,
            Time.deltaTime * rotationSpeed
        );

        transform.rotation = Quaternion.Euler(
            0f,
            0f,
            -currentAngle
        );
    }
}