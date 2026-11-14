using UnityEngine;

public static class BuildingSnapper
{
    // Правила совместимости элементов (кто к чему может крепиться)
    public static bool CanAttach(BuildElementType parentType, BuildElementType childType)
    {
        switch (parentType)
        {
            case BuildElementType.Foundation:
                return childType == BuildElementType.Wall; // На фундамент — только стены

            case BuildElementType.Overlap:
                return childType == BuildElementType.Wall; // На перекрытие — только стены

            case BuildElementType.Wall:
                // На стену — окна, балконы, перекрытия и всё, что крепится только на стену
                return childType == BuildElementType.Window
                    || childType == BuildElementType.Balcony
                    || childType == BuildElementType.Overlap
                    || childType == BuildElementType.WallMounted;

            case BuildElementType.Window:
                return childType == BuildElementType.WindowDecor; // На окно — только наличники, сандрики, архивольты

            default:
                return false;
        }
    }

    // Безопасная привязка фундамента строго на плоскость (Plane)
    public static bool TrySnapFoundation(Ray ray, float maxDistance, Transform buildPlane, float gridStep, out Vector3 snapPosition)
    {
        snapPosition = Vector3.zero;

        if (buildPlane == null) return false;

        // Создаем математическую плоскость на основе объекта buildPlane
        Plane plane = new Plane(buildPlane.up, buildPlane.position);

        // Проверяем, пересекает ли луч эту плоскость
        if (plane.Raycast(ray, out float enter) && enter <= maxDistance)
        {
            Vector3 hitPoint = ray.GetPoint(enter);

            // Привязываем координаты к сетке
            float x = Mathf.Round(hitPoint.x / gridStep) * gridStep;
            float z = Mathf.Round(hitPoint.z / gridStep) * gridStep;

            // Высота фиксируется по уровню плоскости (с небольшим отдвигом во избежание Z-fighting)
            snapPosition = new Vector3(x, buildPlane.position.y, z);
            return true;
        }

        return false;
    }
    // Проверка, находится ли фундамент в пределах игровой плоскости (Plane)
    public static bool IsInsideBuildPlane(Vector3 ghostCenter, Vector3 ghostSize, Transform buildPlane)
    {
        if (buildPlane == null) return false;

        // Переводим мировые координаты центра призрака в локальные координаты плоскости
        Vector3 localPos = buildPlane.InverseTransformPoint(ghostCenter);

        // Стандартный Plane в Unity имеет размер 10х10 юнитов (от -5 до 5 в локальном пространстве)
        // Учитываем половину размера фундамента, чтобы он не вылезал за края
        float halfW = ghostSize.x * 0.5f;
        float halfD = ghostSize.z * 0.5f;

        float minX = -5f + halfW;
        float maxX = 5f - halfW;
        float minZ = -5f + halfD;
        float maxZ = 5f - halfD;

        // Проверяем, находится ли центр в пределах сетки Plane
        bool insideX = localPos.x >= minX && localPos.x <= maxX;
        bool insideZ = localPos.z >= minZ && localPos.z <= maxZ;

        return insideX && insideZ;
    }


}

