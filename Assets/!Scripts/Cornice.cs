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




    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
