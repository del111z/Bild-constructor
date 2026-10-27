using UnityEngine;

public static class BuildingSnapper
{
    // 1. Привязка фундамента к сетке
    public static Vector3 SnapFoundation(Vector3 hitPoint, float gridStep)
    {
        float x = Mathf.Round(hitPoint.x / gridStep) * gridStep;
        float z = Mathf.Round(hitPoint.z / gridStep) * gridStep;
        return new Vector3(x, 0.01f, z);
    }

    // 2. Поиск ближайшей точки для стены на фундаменте
    public static bool TrySnapWall(Vector3 hitPoint, float maxDistance, out Vector3 snapPosition, out Quaternion snapRotation)
    {
        snapPosition = hitPoint;
        snapRotation = Quaternion.identity;

        Collider[] hits = Physics.OverlapSphere(hitPoint, maxDistance);
        BuildElement closestFoundation = null;
        float minDist = float.MaxValue;

        foreach (Collider hit in hits)
        {
            BuildElement element = hit.GetComponentInParent<BuildElement>();
            if (element != null && element.type == BuildElementType.Foundation)
            {
                foreach (Transform anchor in element.wallAnchors)
                {
                    if (anchor == null) continue;

                    float dist = Vector3.Distance(hitPoint, anchor.position);
                    if (dist < minDist)
                    {
                        minDist = dist;
                        closestFoundation = element;
                        snapPosition = anchor.position;
                        snapRotation = anchor.rotation;
                    }
                }
            }
        }
        return closestFoundation != null && minDist < 2f;
    }



}
