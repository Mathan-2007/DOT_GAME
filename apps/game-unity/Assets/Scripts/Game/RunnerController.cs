// Drives RunnerMotor at a fixed 1/60 s and moves the runner's transform.
// FixedUpdate = game rules (deterministic). Update = interpolate between the last two
// fixed states so motion is smooth at 30, 60 or 120 Hz displays.
using DotBoard.Runner;
using DotBoard.Sim;
using UnityEngine;

namespace DotBoard.Game
{
    [DefaultExecutionOrder(-50)]
    public sealed class RunnerController : MonoBehaviour
    {
        public RunnerInput input;
        [Tooltip("Child that holds the runner's mesh. Squashed while rolling until real animations exist.")]
        public Transform body;
        public bool beginOnStart = true;

        public RunnerMotor Motor { get; private set; }
        public GameConfig Config { get; private set; }
        public RunnerState Visual { get; private set; }

        RunnerState prev, curr;
        Vector3 bodyScale, bodyPos;

        void Awake()
        {
            Time.fixedDeltaTime = (float)RunnerMotor.FixedDt; // also set in Project Settings > Time
            if (input == null) input = GetComponent<RunnerInput>();
            if (body != null) { bodyScale = body.localScale; bodyPos = body.localPosition; }
            Config = new GameConfig(); // real config comes from POST /runs/start in step 8
            Motor = new RunnerMotor(Config);
            prev = curr = Motor.State;
            Apply(curr);
        }

        void Start() { if (beginOnStart) BeginRun(Config); }

        public void BeginRun(GameConfig config)
        {
            Config = config ?? new GameConfig();
            Motor = new RunnerMotor(Config);
            Motor.Begin();
            if (input != null) input.Clear();
            prev = curr = Motor.State;
            Apply(curr);
        }

        void FixedUpdate()
        {
            if (input != null)
                for (var a = input.Dequeue(); a != RunnerAction.None; a = input.Dequeue()) Motor.Apply(a);
            prev = curr;
            Motor.Step();
            curr = Motor.State;
        }

        void Update()
        {
            // How far we are between the last fixed step and the next one.
            float k = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            Apply(RunnerState.Lerp(prev, curr, k));
        }

        void Apply(in RunnerState s)
        {
            Visual = s;
            transform.position = new Vector3((float)s.X, (float)s.Y, (float)s.Z);
            if (body == null) return;
            // Placeholder roll pose: half height, feet stay on the ground.
            float h = s.Rolling ? 0.5f : 1f;
            body.localScale = new Vector3(bodyScale.x, bodyScale.y * h, bodyScale.z);
            body.localPosition = new Vector3(bodyPos.x, bodyPos.y * h, bodyPos.z);
        }
    }
}
