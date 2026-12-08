using UnityEngine;

/// <summary>
/// Утилитарные методы для привязки строительных элементов к сетке,
/// проверки совместимости и доводки позиций (карнизы, фундаменты).
/// </summary>
public static class BuildingSnapper
{
    private const float PlaneHalfSize = 5f;

    /// <summary>
    /// Правила совместимости элементов (кто к чему может крепиться).
    /// </summary>
    public static bool CanAttach(BuildElementType parentType, BuildElementType childType)
    {
        switch (parentType)
        {
            case BuildElementType.Foundation:
                return childType == BuildElementType.Wall
                    || childType == BuildElementType.Stairs;

            case BuildElementType.Wall:
                return childType == BuildElementType.Wall
                    || childType == BuildElementType.Window
                    || childType == BuildElementType.Balcony
                    || childType == BuildElementType.Overlap;

            case BuildElementType.Overlap:
                return childType == BuildElementType.InterfloorCornice
                    || childType == BuildElementType.Wall
                    || childType == BuildElementType.Roof
                    || childType == BuildElementType.Stairs;

            case BuildElementType.Stairs:
                return childType == BuildElementType.Handrail;

            default:
                return false;
        }
    }

    /// <summary>
    /// Безопасная привязка фундамента строго на плоскость (Plane).
    /// </summary>
    public static bool TrySnapFoundation(
        Ray ray,
        float maxDistance,
        Transform buildPlane,
        float gridStep,
        out Vector3 snapPosition)
    {
        snapPosition = Vector3.zero;

        if (buildPlane == null)
        {
            return false;
        }

        // Создаем математическую плоскость на основе объекта buildPlane
        Plane plane = new Plane(buildPlane.up, buildPlane.position);

        // Проверяем, пересекает ли луч эту плоскость
        if (!plane.Raycast(ray, out float enterDistance) || enterDistance > maxDistance)
        {
            return false;
        }

        Vector3 hitPoint = ray.GetPoint(enterDistance);

        // Привязываем координаты к сетке
        float x = Mathf.Round(hitPoint.x / gridStep) * gridStep;
        float z = Mathf.Round(hitPoint.z / gridStep) * gridStep;

        // Высота фиксируется по уровню плоскости (с небольшим отдвигом во избежание Z-fighting)
        snapPosition = new Vector3(x, buildPlane.position.y, z);
        return true;
    }

    /// <summary>
    /// Проверка, находится ли фундамент в пределах игровой плоскости (Plane).
    /// </summary>
    public static bool IsInsideBuildPlane(Vector3 ghostCenter, Vector3 ghostSize, Transform buildPlane)
    {
        if (buildPlane == null)
        {
            return false;
        }

        // Переводим мировые координаты центра призрака в локальные координаты плоскости
        Vector3 localPosition = buildPlane.InverseTransformPoint(ghostCenter);

        // Стандартный Plane в Unity имеет размер 10х10 юнитов (от -5 до 5 в локальном пространстве)
        // Учитываем половину размера фундамента, чтобы он не вылезал за края
        float halfWidth = ghostSize.x * 0.5f;
        float halfDepth = ghostSize.z * 0.5f;

        float minX = -PlaneHalfSize + halfWidth;
        float maxX = PlaneHalfSize - halfWidth;
        float minZ = -PlaneHalfSize + halfDepth;
        float maxZ = PlaneHalfSize - halfDepth;

        // Проверяем, находится ли центр в пределах сетки Plane
        bool isInsideX = localPosition.x >= minX && localPosition.x <= maxX;
        bool isInsideZ = localPosition.z >= minZ && localPosition.z <= maxZ;

        return isInsideX && isInsideZ;
    }

    /// <summary>
    /// Доводка карниза, прицепленного к боковой грани перекрытия:
    /// верх карниза выравнивается по верху перекрытия, а вдоль грани - по длине плиты.
    /// </summary>
    public static void SnapCorniceToOverlapSide(
        Vector3 hitNormal,
        Collider overlapCollider,
        Vector3 obbExtents,
        ref Vector3 center)
    {
        if (overlapCollider == null)
        {
            return;
        }

        Bounds overlapBounds = overlapCollider.bounds;   // мировой AABB перекрытия

        // 1) Вертикаль: верх карниза = верху перекрытия.
        //    Если карниз должен «висеть» внизу плиты, замени на: center.y = overlapBounds.min.y + obbExtents.y;
        center.y = overlapBounds.max.y - obbExtents.y;

        // 2) Вдоль грани: направление стороны перекрытия (горизонтально, перпендикулярно нормали)
        Vector3 sideDirection = Vector3.Cross(Vector3.up, hitNormal).normalized;

        float slabHalfLength = Vector3.Dot(overlapBounds.size, sideDirection) * 0.5f;
        float corniceHalfLength = Mathf.Abs(Vector3.Dot(obbExtents, sideDirection));

        // центр плиты вдоль грани
        float slabCenter = Vector3.Dot(overlapBounds.center, sideDirection);

        // жёстко: карниз не вылезает за края плиты
        float currentCorniceCenter = Vector3.Dot(center, sideDirection);
        float clampedCenter = Mathf.Clamp(
            currentCorniceCenter,
            slabCenter - slabHalfLength + corniceHalfLength,
            slabCenter + slabHalfLength - corniceHalfLength);

        center += sideDirection * (clampedCenter - currentCorniceCenter);
    }
}