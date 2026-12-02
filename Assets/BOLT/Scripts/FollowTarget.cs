using UnityEngine;

public class FollowTarget : MonoBehaviour
{
    public Transform target;
    public Vector3 offset;
    public bool followRotation = false;

    void LateUpdate()
    {
        if (target == null) return;

        transform.position = target.position + offset;

        if (followRotation)
            transform.rotation = target.rotation;
    }
}