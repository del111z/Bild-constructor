using UnityEngine;

/*
* Межэтажный карниз (префаб karniz1_container). Скрипт вешается на корень префаба (контейнер).
* карниз появляется через model spawner и устанавливается через ghost placing
* стену карниз ищет сам: стена — это только объект, созданный из префаба стены (поле wallPrefab).
*   У стены должен быть коллайдер
* положение: карниз прижат задней стороной к боковой (длинной) грани стены без зазора и не заходит в стену;
*   верх карниза на уровне верха стены (карниз не выше стены);
*   край карниза совпадает с концом стены (без отступа), остальная длина идёт вдоль стены к её середине
* карниз ставится только у левого или правого конца стены, с любой из двух длинных граней. Посередине стены карниз не ставится:
*   цельтесь в верх стены или в самый верх её боковой грани не дальше endZone метров от конца стены
*   (какую грань и какой конец взять, определяется по точке прицеливания)
* размер карниза не меняется. Стена короче карниза (длина стены меньше длины карниза) — карниз поставить нельзя
* карниз помнит стену, грань и конец: стену растянули или подвинули — карниз идёт за своим концом.
*   Если стену удаляют — карниз удаляется вместе с ней
* ось «вверх» карниза — вертикаль контейнера (контейнер не должен быть наклонён: поворачивается только вокруг Y)
*/

public class Cornice : MonoBehaviour
{
    // Геометрия стены, посчитанная по её мешам. Оси определяются по самой модели:
    // вертикальная — та, что ближе к «вверх», длина — большая из двух горизонтальных, толщина — меньшая
    private struct WallBox
    {
        public Transform root;
        public Vector3 localCenter;
        public Vector3 localSize;// размер меша в осях модели при масштабе 1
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

    [Header("Поиск стены")]
    [Tooltip("Префаб стены. Стеной считается только объект, созданный из этого префаба (его имя начинается с имени префаба, например 'Имя(Clone)')")]
    public GameObject wallPrefab;

    [Tooltip("Насколько далеко от точки прицеливания (в метрах) искать стену")]
    public float searchDistance = 0.5f;

    [Tooltip("Целиться нужно в верх стены: точка прицеливания по высоте не дальше этого числа (в метрах) от верха стены")]
    public float topZone = 0.3f;

    [Tooltip("Карниз ставится только у конца стены: точка прицеливания не дальше этого числа (в метрах) от конца стены. Посередине стены карниз не ставится")]
    public float endZone = 0.5f;

    [Header("Модель")]
    [Tooltip("Какой стороной карниз прижимается к стене. Выключено: задняя сторона — в сторону минуса глубинной оси модели (лицевая — плюса). " +
             "Если карниз ставится лицом к стене (спиной наружу) — включите")]
    public bool backIsPositive = false;


    private bool measured;
    private Vector3 baseScale = Vector3.one;// масштаб префаба
    private Vector3 meshSize = Vector3.one;// размер меша при масштабе 1 (в осях контейнера)
    private Vector3 meshCenter = Vector3.zero;
    private int lengthAxis;// ось контейнера, вдоль которой карниз длинный: 0 — X, 2 — Z
    private int depthAxis;// ось контейнера, по которой карниз «выступает» от стены: другая горизонтальная ось

    private Transform candidateWall;// стена, грань и конец, найденные в Awake (привязка — в Start)
    private int candidateFace;
    private int candidateEnd;
    private Transform supportRoot;// стена, на которой стоит карниз
    private int supportFace;// у какой длинной грани: 0 — +Across, 1 — −Across
    private int supportEnd;// у какого конца стены: +1 — конец по направлению Along, −1 — противоположный
    private bool hadSupport;// карниз уже привязан к стене (чтобы отличить удалённую стену от „стены ещё нет“)

    // последняя измеренная стена: размер меша не меняется при растягивании (меняется только масштаб), поэтому меряем один раз
    private Transform measuredRoot;
    private Vector3 measuredSize;
    private Vector3 measuredCenter;
    private bool measuredOk;



    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
