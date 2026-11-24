using UnityEngine;

public class CorniceSlabAttacher : MonoBehaviour
{

    public enum LengthAxis { Auto, X, Z }

    // Геометрия стены, посчитанная по её габаритам. Оси определяются по самой модели:
    // вертикальная — та, что ближе к «вверх», длина — большая из двух горизонтальных, толщина — меньшая
    private struct WallBox
    {
        public Transform root;
        public Vector3 localCenter;
        public Vector3 localSize;// размер в осях модели при масштабе 1
        public int vertical;// номера осей модели: 0 — X, 1 — Y, 2 — Z
        public int length;
        public int thickness;

        public Vector3 Center => root.TransformPoint(localCenter);
        public float Top => Center.y + Half(vertical);
        public float Length => 2f * Half(length);
        public float Thickness => 2f * Half(thickness);

        // единичное горизонтальное направление вдоль стены
        public Vector3 Along
        {
            get
            {
                Vector3 direction = length == 0 ? root.right : length == 1 ? root.up : root.forward;
                direction.y = 0f;
                return direction.normalized;
            }
        }

        // единичное горизонтальное направление поперёк стены
        public Vector3 Across => Vector3.Cross(Along, Vector3.up);

        private float Half(int axis)
        {
            return 0.5f * localSize[axis] * Mathf.Abs(root.lossyScale[axis]);
        }
    }

    [Header("Привязка к стене")]
    [Tooltip("Привязка только у верха стены: по высоте элемент должен задевать зону от «верх стены − это число» до «верх стены + это число» (в метрах)")]
    public float topZone = 0.3f;

    [Tooltip("Насколько далеко (в метрах) от элемента искать стену")]
    public float searchDistance = 0.5f;

    [Tooltip("Минимальная длина стены (в метрах). 0 — длина самого элемента: стена короче элемента не подходит")]
    public float minWallLength = 0f;

    [Header("Модель")]
    [Tooltip("Ось модели, вдоль которой элемент подгоняется под длину стены. Auto — большая из двух горизонтальных осей (при равенстве — X)")]
    public LengthAxis lengthAxisMode = LengthAxis.Auto;

    [Tooltip("Выключено: лицевая сторона модели — в сторону плюса глубинной оси (от стены), задняя прижимается к стене. Включить, если элемент ставится лицом к стене")]
    public bool flipFacing = false;


    // габариты самой модели (в осях корня при масштабе 1)
    private bool measured;
    private Vector3 meshSize = Vector3.one;
    private int lengthAxis;// ось, вдоль которой элемент подгоняется под стену: 0 — X, 2 — Z
    private int depthAxis;// ось, по которой элемент «выступает» от стены: другая горизонтальная ось

    // компонент на контейнере PlacedBlock
    private PlacedBlock block;
    private BuildElement element;
    private bool isDriver;
    private Transform supportRoot;// корень стены (контейнер PlacedBlock стены или сам объект стены)
    private int supportFace;// 0 — длинная грань +Across, 1 — длинная грань −Across, 2 — торец +Along, 3 — торец −Along
    private bool bound;// элемент привязан к стене
    private bool firstUpdate = true;// в первом кадре всегда ищем стену (элемент мог встать ровно в нулевую позу)
    private Vector3 lastPosition;
    private Quaternion lastRotation = Quaternion.identity;
    private float failedLength = -1f;// длина, которую не удалось выставить (чтобы не пробовать каждый кадр)

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
