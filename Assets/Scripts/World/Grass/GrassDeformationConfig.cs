using UnityEngine;

namespace World.Grass
{
    [CreateAssetMenu(menuName = "RPG/World/Grass Deformation")]
    public sealed class GrassDeformationConfig : ScriptableObject
    {
        [field: SerializeField, Tooltip("Включает пригибание травы игроком и NPC. Изменение применяется во время игры; при отключении карта освобождается, ветер сохраняется.")]
        public bool Enabled { get; private set; } = true;
        [field: SerializeField, Tooltip("Compute-шейдер, который каждый кадр обновляет карту следов и восстановления травы. Без него интерактивная деформация не работает.")]
        public ComputeShader Compute { get; private set; }
        [field: SerializeField, Tooltip("Шейдер интерактивной травы. По нему система находит рендереры травы и расширяет их границы, чтобы пригнутые растения не исчезали из кадра. Без ссылки система не запускается.")]
        public Shader GrassShader { get; private set; }
        [field: SerializeField, Min(32), Tooltip("Размер квадратной карты следов в пикселях. Больше значение — подробнее следы, но выше расход памяти и нагрузка на видеокарту. При изменении во время игры карта создаётся заново, а старые следы исчезают.")]
        public int Resolution { get; private set; } = 256;
        [field: SerializeField, Min(4f), Tooltip("Длина стороны квадратной области следов вокруг игрока, в метрах. Большая область охватывает больше пространства, но при том же разрешении следы становятся менее подробными. Изменение пересоздаёт карту и удаляет старые следы.")]
        public float WorldSize { get; private set; } = 24f;
        [field: SerializeField, Range(1, 64), Tooltip("Максимум персонажей, одновременно записывающих следы на карту. Одно место зарезервировано для игрока; остальные занимают ближайшие NPC. Большее значение увеличивает нагрузку на видеокарту.")]
        public int EntitySlots { get; private set; } = 16;
        [field: SerializeField, Min(0.1f), Tooltip("Множитель горизонтального радиуса капсулы персонажа для отпечатка игрока и NPC.")]
        public float SourceRadiusMultiplier { get; private set; } = 1.6f;
        [field: SerializeField, Range(0f, 1f), Tooltip("Сила прижима игроком и NPC. Ноль отключает новые отпечатки; оставленные следы продолжают восстанавливаться.")]
        public float SourceStrength { get; private set; } = 1f;
        [field: SerializeField, Range(0f, 1f), Tooltip("Доля силы прижима, когда персонаж стоит на месте. При движении сила плавно возрастает от этого значения до Source Strength.")]
        public float StationaryStrength { get; private set; } = 0.45f;
        [field: SerializeField, Min(0.1f), Tooltip("Горизонтальная скорость в метрах в секунду, при которой достигается полная сила прижима. Также задаёт масштаб скорости повторного касания для изменения направления травы.")]
        public float SpeedForMaxStrength { get; private set; } = 4f;
        [field: SerializeField, Min(0f), Tooltip("Сколько секунд трава сохраняет пригиб после последнего касания, прежде чем начать восстанавливаться.")]
        public float HoldDuration { get; private set; } = 1f;
        [field: SerializeField, Min(0.05f), Tooltip("За сколько секунд оставленный след теряет половину силы. Восстановление продолжается и после выхода персонажа из области касания.")]
        public float RecoveryHalfLife { get; private set; } = 1.5f;
        [field: SerializeField, Min(0f), Tooltip("Частота покачивания травы при восстановлении, в колебаниях в секунду. Чем больше значение, тем быстрее трава раскачивается; ноль отключает колебания. Скорость затухания задаётся отдельно в Recovery Half Life.")]
        public float RecoveryFrequency { get; private set; } = 0.8f;
        [field: SerializeField, Min(0.05f), Tooltip("Скорость усиления прижима при новом касании. Не влияет на восстановление оставленного следа.")]
        public float PressSpeed { get; private set; } = 18f;
        [field: SerializeField, Min(0f), Tooltip("Запас расстояния в метрах для уже выбранных NPC, когда доступных мест на карте не хватает всем. Уменьшает частое переключение между NPC на похожем расстоянии от игрока.")]
        public float SelectionHysteresis { get; private set; } = 0.75f;
        [field: SerializeField, Min(0.1f), Tooltip("Максимальное перемещение персонажа за кадр в метрах, при котором между старым и новым положением рисуется непрерывный след. Более длинный скачок считается телепортацией; для игрока он также очищает историю карты.")]
        public float MaxSweepDistance { get; private set; } = 3f;
        [field: SerializeField, Min(0f), Tooltip("Максимальная величина горизонтального смещения травы от полного прижима, в метрах. Фактическое смещение зависит от силы следа, высоты и маски вершин растения.")]
        public float HorizontalBend { get; private set; } = 0.45f;
        [field: SerializeField, Min(0f), Tooltip("Множитель опускания травы при горизонтальном изгибе. Ноль оставляет только смещение вбок; значение 1 даёт полное рассчитанное опускание. Значения выше 1 не усиливают эффект.")]
        public float DownwardBend { get; private set; } = 0.65f;
        [field: SerializeField, Range(0f, 1f), Tooltip("Дополнительное прижатие травы к земле под центром персонажа, независимо от его скорости. Ноль отключает этот эффект, единица даёт максимальный прижим. На силу также влияет Source Strength.")]
        public float CenterFlattening { get; private set; } = 1f;
        [field: SerializeField, Min(0.1f), Tooltip("Радиус дополнительного прижатия вокруг центра персонажа, в радиусах его капсулы. Прижим максимален в центре и плавно сходит на нет к краю; его область не выходит за общий радиус следа.")]
        public float CenterRadiusMultiplier { get; private set; } = 2f;
        [field: SerializeField, Range(0f, 1f), Tooltip("Скорость смены направления уже прижатой травы в центре персонажа относительно Press Speed. Ноль удерживает направление в центре, единица убирает дополнительное замедление. К краю области прижатия замедление плавно исчезает; сила прижима меняется независимо.")]
        public float CenterDirectionResponse { get; private set; } = 0.12f;
        [field: SerializeField, Min(0f), Tooltip("Максимальная скорость смены направления сильно пригнутой травы при повторном касании, в градусах в секунду. Слабое или медленное касание действует мягче; ноль удерживает её прежнее направление.")]
        public float RecontactTurnSpeed { get; private set; } = 120f;
        [field: SerializeField, Range(0.001f, 1f), Tooltip("Сила пригиба, при которой трава полностью удерживает прежнее направление. Более слабый пригиб быстрее подстраивается под движение персонажа; переход между режимами плавный.")]
        public float DirectionRetentionStrength { get; private set; } = 0.25f;
        [field: SerializeField, Min(0.05f), Tooltip("Допуск по высоте в метрах. Помогает разделять следы на разных уровнях и плавно ограничивает деформацию у нижней и верхней границ области действия по высоте.")]
        public float HeightTolerance { get; private set; } = 0.3f;
        [field: SerializeField, Min(0.1f), Tooltip("Высота над уровнем контакта в метрах, до которой действует деформация. Выше этой высоты влияние плавно ослабевает на расстоянии Height Tolerance.")]
        public float MaxBladeHeight { get; private set; } = 2f;
    }
}
