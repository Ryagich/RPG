using UnityEngine;

namespace CameraScripts
{
    [CreateAssetMenu(fileName = "SprintCameraConfig", menuName = "configs/Camera/Sprint Camera Config")]
    public sealed class SprintCameraConfig : ScriptableObject
    {
        [field: Header("Угол обзора при спринте")]
        [field: SerializeField, Tooltip("Включает плавное расширение угла обзора при спринте. При отключении камера возвращается к исходному углу.")]
        public bool Enabled { get; private set; } = true;

        [field: SerializeField, Min(0f), Tooltip("Прибавка к исходному вертикальному углу обзора при спринте, в градусах.")]
        public float FieldOfViewIncrease { get; private set; } = 4f;

        [field: SerializeField, Min(0.01f), Tooltip("Время сглаживания расширения угла обзора при переходе в спринт, в секундах. Большее значение делает переход медленнее.")]
        public float EnterSmoothTime { get; private set; } = 0.35f;

        [field: SerializeField, Min(0.01f), Tooltip("Время сглаживания возврата к исходному углу обзора, в секундах. Большее значение делает переход медленнее.")]
        public float ExitSmoothTime { get; private set; } = 0.45f;
    }
}
