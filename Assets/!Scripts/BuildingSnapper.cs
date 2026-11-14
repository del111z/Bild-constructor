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


    // ---------- определение типа элемента (этап 7) ----------

    // Тип правил для объекта (префаба или поставленного блока).
    // Если в BuildElement тип не менялся (по умолчанию стоит Foundation) или BuildElement нет вообще,
    // тип определяется по имени модели (стена / окно / дверь / ...). Так забытая настройка в префабе не ломает правила.
    public static BuildElementType ResolveType(GameObject go)
    {
        if (go == null) return BuildElementType.Free;
        if (go.GetComponent<Slab>() != null) return BuildElementType.Overlap;

        BuildElement element = go.GetComponent<BuildElement>();
        if (element != null && element.type != BuildElementType.Foundation)
            return element.type;

        if (TryInferTypeByName(go.name, out BuildElementType inferred))
            return inferred;

        if (element != null) return element.type;
        return BuildElementType.Free;   // нет ни BuildElement, ни понятного имени: самостоятельный объект
    }

    // Тип элемента, на который навели луч: идём от коллайдера вверх по иерархии
    public static bool TryGetElementType(Collider c, out BuildElementType type)
    {
        type = BuildElementType.Free;
        if (c == null) return false;

        for (Transform t = c.transform; t != null; t = t.parent)
        {
            if (t.GetComponent<Slab>() != null)
            {
                type = BuildElementType.Overlap;
                return true;
            }

            if (t.GetComponent<BuildElement>() != null)
            {
                type = ResolveType(t.gameObject);
                return true;
            }

            if (t.GetComponent<PlacedBlock>() != null && TryInferTypeByName(t.name, out type))
                return true;
        }
        return false;
    }

    private static readonly string[] decorKeys = { "archivolt", "архивольт", "sandrik", "сандрик", "nalichnik", "platband", "наличник", "cornice", "карниз" };
    private static readonly string[] wallMountedFirstKeys = { "fire", "пожар", "door", "двер" };
    private static readonly string[] bayKeys = { "bay_window", "baywindow", "bay window", "эркер" };
    private static readonly string[] windowKeys = { "window", "окн" };
    private static readonly string[] balconyKeys = { "balcon", "балкон" };
    private static readonly string[] foundationKeys = { "foundation", "фундамент" };
    private static readonly string[] wallKeys = { "wall", "стен" };
    private static readonly string[] slabKeys = { "slab", "overlap", "перекрыт" };
    private static readonly string[] freeKeys = { "stair", "ladder", "лестниц", "column", "колонн" };
    private static readonly string[] wallMountedKeys = { "terrace", "terras", "террас", "терас", "roof", "крыш", "mailbox", "почт", "rust", "руст", "lantern", "lamp", "фонар", "birdhouse", "скворечн" };

    private static bool HasAny(string s, string[] keys)
    {
        for (int i = 0; i < keys.Length; i++)
            if (s.Contains(keys[i])) return true;
        return false;
    }

    public static bool TryInferTypeByName(string name, out BuildElementType type)
    {
        type = BuildElementType.Free;
        if (string.IsNullOrEmpty(name)) return false;
        string s = name.ToLowerInvariant();

        if (HasAny(s, decorKeys)) { type = BuildElementType.WindowDecor; return true; }
        if (HasAny(s, wallMountedFirstKeys)) { type = BuildElementType.WallMounted; return true; }
        if (HasAny(s, bayKeys)) { type = BuildElementType.WallMounted; return true; }
        if (HasAny(s, windowKeys)) { type = BuildElementType.Window; return true; }
        if (HasAny(s, balconyKeys)) { type = BuildElementType.Balcony; return true; }
        if (HasAny(s, foundationKeys)) { type = BuildElementType.Foundation; return true; }
        if (HasAny(s, wallKeys)) { type = BuildElementType.Wall; return true; }
        if (HasAny(s, slabKeys)) { type = BuildElementType.Overlap; return true; }
        if (HasAny(s, freeKeys)) { type = BuildElementType.Free; return true; }
        if (HasAny(s, wallMountedKeys)) { type = BuildElementType.WallMounted; return true; }
        return false;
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

