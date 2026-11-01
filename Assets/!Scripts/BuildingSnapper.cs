using UnityEngine;

public static class BuildingSnapper
{
    // Привязка фундамента к сетке
    public static Vector3 SnapFoundation(Vector3 hitPoint, float gridStep)
    {
        float x = Mathf.Round(hitPoint.x / gridStep) * gridStep;
        float z = Mathf.Round(hitPoint.z / gridStep) * gridStep;

        x = Mathf.Round(x * 100f) / 100f;
        z = Mathf.Round(z * 100f) / 100f;

        return new Vector3(x, 0.01f, z);
    }

    // Правила совместимости элементов (кто к чему может крепиться)
    public static bool CanAttach(BuildElementType parentType, BuildElementType childType)
    {
        switch (parentType)
        {
            case BuildElementType.Foundation:
                return childType == BuildElementType.Wall; // На фундамент — только стены

            case BuildElementType.Wall:
                return childType == BuildElementType.Window || childType == BuildElementType.Balcony; // На стену — окна или балконы

            default:
                return false;
        }
    }

    // Поиск ближайшей точки для стены на фундаменте
    public static bool TrySnapWall(Vector3 hitPoint, float maxDistance, BuildElementType requestedType, out Vector3 snapPosition, out Quaternion snapRotation)
    {
        snapPosition = hitPoint;
        snapRotation = Quaternion.identity;

        Collider[] hits = Physics.OverlapSphere(hitPoint, maxDistance);
        BuildElement closestFoundation = null;
        float minDist = float.MaxValue;

        foreach (Collider hit in hits)
        {
            BuildElement element = hit.GetComponentInParent<BuildElement>();

            if (element != null && CanAttach(element.type, requestedType))
            {
                // Выбираем правильный массив якорей: для фундамента — wallAnchors, для стены — windowAnchors
                Transform[] anchors = (element.type == BuildElementType.Foundation) ? element.wallAnchors : element.windowAnchors;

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
