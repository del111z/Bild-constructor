using UnityEngine;
// using UnityEngine.InputSystem.HID;

public static class BuildingSnapper
{
    // ѕравила совместимости элементов (кто к чему может крепитьс€)
    public static bool CanAttach(BuildElementType parentType, BuildElementType childType)
    {
        switch (parentType)
        {
            case BuildElementType.Foundation:
                return childType == BuildElementType.Wall || childType == BuildElementType.Stairs;

            case BuildElementType.Wall:
                return childType == BuildElementType.Wall || childType == BuildElementType.Window || childType == BuildElementType.Balcony || childType == BuildElementType.Overlap; // Ќа стену Ч окна или балконы

            case BuildElementType.Overlap:
                return childType == BuildElementType.InterfloorCornice || childType == BuildElementType.Wall || childType == BuildElementType.Roof || childType == BuildElementType.Stairs;

            case BuildElementType.Stairs:
                return childType == BuildElementType.Handrail;

            default:
                return false;
        }
    }

    // Ѕезопасна€ прив€зка фундамента строго на плоскость (Plane)
    public static bool TrySnapFoundation(Ray ray, float maxDistance, Transform buildPlane, float gridStep, out Vector3 snapPosition)
    {
        snapPosition = Vector3.zero;

        if (buildPlane == null) return false;

        // —оздаем математическую плоскость на основе объекта buildPlane
        Plane plane = new Plane(buildPlane.up, buildPlane.position);

        // ѕровер€ем, пересекает ли луч эту плоскость
        if (plane.Raycast(ray, out float enter) && enter <= maxDistance)
        {
            Vector3 hitPoint = ray.GetPoint(enter);

            // ѕрив€зываем координаты к сетке
            float x = Mathf.Round(hitPoint.x / gridStep) * gridStep;
            float z = Mathf.Round(hitPoint.z / gridStep) * gridStep;

            // ¬ысота фиксируетс€ по уровню плоскости (с небольшим отдвигом во избежание Z-fighting)
            snapPosition = new Vector3(x, buildPlane.position.y, z);
            return true;
        }

        return false;
    }
    // ѕроверка, находитс€ ли фундамент в пределах игровой плоскости (Plane)
    public static bool IsInsideBuildPlane(Vector3 ghostCenter, Vector3 ghostSize, Transform buildPlane)
    {
        if (buildPlane == null) return false;

        // ѕереводим мировые координаты центра призрака в локальные координаты плоскости
        Vector3 localPos = buildPlane.InverseTransformPoint(ghostCenter);

        // —тандартный Plane в Unity имеет размер 10х10 юнитов (от -5 до 5 в локальном пространстве)
        // ”читываем половину размера фундамента, чтобы он не вылезал за кра€
        float halfW = ghostSize.x * 0.5f;
        float halfD = ghostSize.z * 0.5f;

        float minX = -5f + halfW;
        float maxX = 5f - halfW;
        float minZ = -5f + halfD;
        float maxZ = 5f - halfD;

        // ѕровер€ем, находитс€ ли центр в пределах сетки Plane
        bool insideX = localPos.x >= minX && localPos.x <= maxX;
        bool insideZ = localPos.z >= minZ && localPos.z <= maxZ;

        return insideX && insideZ;
    }

    /// <summary>
    /// ƒоводка карниза, прицепленного к боковой грани перекрыти€:
    /// верх карниза выравниваетс€ по верху перекрыти€, а вдоль грани Ч по длине плиты.
    /// </summary>
    public static void SnapCorniceToOverlapSide(Vector3 hitNormal, Collider overlapCollider, Vector3 obbExt, ref Vector3 center)
    {
        if (overlapCollider == null) return;
        Bounds pb = overlapCollider.bounds;   // мировой AABB перекрыти€

        // 1) ¬ертикаль: верх карниза = верху перекрыти€.
        //    ≈сли карниз должен Ђвисетьї внизу плиты, замени на: center.y = pb.min.y + obbExt.y;
        center.y = pb.max.y - obbExt.y;

        // 2) ¬доль грани: направление стороны перекрыти€ (горизонтально, перпендикул€рно нормали)
        Vector3 side = Vector3.Cross(Vector3.up, hitNormal).normalized;

        float slabHalf = Vector3.Dot(pb.size, side) * 0.5f;      // половина длины плиты вдоль грани
        float corniceHalf = Mathf.Abs(Vector3.Dot(obbExt, side)); // половина длины карниза вдоль грани

        // центр плиты вдоль грани
        float slabCenter = Vector3.Dot(pb.center, side);
        // жЄстко: карниз не вылезает за кра€ плиты
        float clamped = Mathf.Clamp(
            Vector3.Dot(center, side),
            slabCenter - slabHalf + corniceHalf,
            slabCenter + slabHalf - corniceHalf);

        center += side * (clamped - Vector3.Dot(center, side));
    }
}
