using System;
using UnityEngine;

/// <summary>
/// ”тилитарные методы дл€ прив€зки строительных элементов к сетке,
/// проверки совместимости и доводки позиций (карнизы, фундаменты).
/// </summary>
public static class BuildingSnapper
{
    private const float PlaneHalfSize = 5f;

    /// <summary>
    /// ѕравила совместимости элементов (кто к чему может крепитьс€).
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
    /// Ѕезопасна€ прив€зка фундамента строго на плоскость (Plane).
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

        // —оздаем математическую плоскость на основе объекта buildPlane
        Plane plane = new Plane(buildPlane.up, buildPlane.position);

        // ѕровер€ем, пересекает ли луч эту плоскость
        if (!plane.Raycast(ray, out float enterDistance) || enterDistance > maxDistance)
        {
            return false;
        }

        Vector3 hitPoint = ray.GetPoint(enterDistance);

        // ѕрив€зываем координаты к сетке
        float x = Mathf.Round(hitPoint.x / gridStep) * gridStep;
        float z = Mathf.Round(hitPoint.z / gridStep) * gridStep;

        // ¬ысота фиксируетс€ по уровню плоскости (с небольшим отдвигом во избежание Z-fighting)
        snapPosition = new Vector3(x, buildPlane.position.y, z);
        return true;
    }

    /// <summary>
    /// ѕроверка, находитс€ ли фундамент в пределах игровой плоскости (Plane).
    /// </summary>
    public static bool IsInsideBuildPlane(Vector3 ghostCenter, Vector3 ghostSize, Transform buildPlane)
    {
        if (buildPlane == null)
        {
            return false;
        }

        // ѕереводим мировые координаты центра призрака в локальные координаты плоскости
        Vector3 localPosition = buildPlane.InverseTransformPoint(ghostCenter);

        // —тандартный Plane в Unity имеет размер 10х10 юнитов (от -5 до 5 в локальном пространстве)
        // ”читываем половину размера фундамента, чтобы он не вылезал за кра€
        float halfWidth = ghostSize.x * 0.5f;
        float halfDepth = ghostSize.z * 0.5f;

        float minX = -PlaneHalfSize + halfWidth;
        float maxX = PlaneHalfSize - halfWidth;
        float minZ = -PlaneHalfSize + halfDepth;
        float maxZ = PlaneHalfSize - halfDepth;

        // ѕровер€ем, находитс€ ли центр в пределах сетки Plane
        bool isInsideX = localPosition.x >= minX && localPosition.x <= maxX;
        bool isInsideZ = localPosition.z >= minZ && localPosition.z <= maxZ;

        return isInsideX && isInsideZ;
    }

    /// <summary>
    /// ƒоводка карниза, прицепленного к боковой грани перекрыти€:
    /// верх карниза выравниваетс€ по верху перекрыти€, а вдоль грани - по длине плиты.
    /// </summary>
    public static void SnapCorniceToOverlapSide(Vector3 hitNormal, Collider overlapCollider, Vector3 obbExtents, ref Vector3 center)
    {
        if (overlapCollider == null)
        {
            return;
        }

        Bounds overlapBounds = overlapCollider.bounds;   // мировой AABB перекрыти€

        // 1) ¬ертикаль: верх карниза = верху перекрыти€.
        //    ≈сли карниз должен Ђвисетьї внизу плиты, замени на: center.y = overlapBounds.min.y + obbExtents.y;
        center.y = overlapBounds.max.y - obbExtents.y;

        // 2) ¬доль грани: направление стороны перекрыти€ (горизонтально, перпендикул€рно нормали)
        Vector3 sideDirection = Vector3.Cross(Vector3.up, hitNormal).normalized;

        // половина длины плиты вдоль грани (модуль Ч направление может смотреть в минус)
        float slabHalfLength = Mathf.Abs(Vector3.Dot(overlapBounds.extents, sideDirection));
        // половина длины карниза вдоль грани
        float corniceHalfLength = Mathf.Abs(Vector3.Dot(obbExtents, sideDirection));


        // центр плиты вдоль грани
        float slabCenter = Vector3.Dot(overlapBounds.center, sideDirection);

        // жЄстко: карниз не вылезает за кра€ плиты

        float clampedCenter = Mathf.Clamp(Vector3.Dot(center, sideDirection), slabCenter - slabHalfLength + corniceHalfLength, slabCenter + slabHalfLength - corniceHalfLength);

        center += sideDirection * (clampedCenter - Vector3.Dot(center, sideDirection));
    }
}