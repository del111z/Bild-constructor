using UnityEngine;
// using UnityEngine.InputSystem.HID;

public static class BuildingSnapper
{
    // Правила совместимости элементов (кто к чему может крепиться)
    public static bool CanAttach(BuildElementType parentType, BuildElementType childType)
    {
        switch (parentType)
        {
            case BuildElementType.Foundation:
                return childType == BuildElementType.Wall; // На фундамент — только стены

            case BuildElementType.Wall:
                return childType == BuildElementType.Wall || childType == BuildElementType.Window || childType == BuildElementType.Balcony || childType == BuildElementType.Overlap; // На стену — окна или балконы

            case BuildElementType.Overlap:
                return childType == BuildElementType.InterfloorCornice || childType == BuildElementType.Wall || childType == BuildElementType.Roof;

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

    /// <summary>
    /// Доводка карниза, прицепленного к боковой грани перекрытия:
    /// верх карниза выравнивается по верху перекрытия, а вдоль грани — по длине плиты.
    /// </summary>
    public static void SnapCorniceToOverlapSide(Vector3 hitNormal, Collider overlapCollider, Vector3 obbExt, ref Vector3 center)
    {
        if (overlapCollider == null) return;
        Bounds pb = overlapCollider.bounds;   // мировой AABB перекрытия

        // 1) Вертикаль: верх карниза = верху перекрытия.
        //    Если карниз должен «висеть» внизу плиты, замени на: center.y = pb.min.y + obbExt.y;
        center.y = pb.max.y - obbExt.y;

        // 2) Вдоль грани: направление стороны перекрытия (горизонтально, перпендикулярно нормали)
        Vector3 side = Vector3.Cross(Vector3.up, hitNormal).normalized;

        float slabHalf = Vector3.Dot(pb.size, side) * 0.5f;      // половина длины плиты вдоль грани
        float corniceHalf = Mathf.Abs(Vector3.Dot(obbExt, side)); // половина длины карниза вдоль грани

        // центр плиты вдоль грани
        float slabCenter = Vector3.Dot(pb.center, side);
        // жёстко: карниз не вылезает за края плиты
        float clamped = Mathf.Clamp(
            Vector3.Dot(center, side),
            slabCenter - slabHalf + corniceHalf,
            slabCenter + slabHalf - corniceHalf);

        center += side * (clamped - Vector3.Dot(center, side));
    }
}
