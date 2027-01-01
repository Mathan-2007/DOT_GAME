// Drives a RunSession at a fixed 1/60 s and moves the runner's transform.
// FixedUpdate = game rules (deterministic). Update = interpolate between the last two
// fixed states so motion is smooth at 30, 60 or 120 Hz displays.
//
// Modes: Player (touch / keys), Demo (Autopilot plays behind the home screen; never reported).
using System;
using DotBoard.Runner;
using DotBoard.Sim;
using UnityEngine;

namespace DotBoard.Game
{
    public enum RunMode { Idle, Player, Demo }

    [DefaultExecutionOrder(-50)]
    public sealed class RunnerController : MonoBehaviour
    {
        public RunnerInput input;

        public RunSession Session { get; private set; }
        public RunnerMotor Motor => Session?.Motor;
        public GameConfig Config => Session?.Config;
        public int Seed => Session?.Seed ?? 0;
        public RunMode Mode { get; private set; }
        public RunnerState Visual { get; private set; }
        public bool Paused { get; private set; }

        /// <summary>A run (or demo) started: rebuild the track from session.Level.</summary>
        public event Action<RunSession> RunStarted;
        /// <summary>Every gameplay event (pickups, moves, near misses, crash), in step order.</summary>
        public event Action<RunEvent> RunEvent;
        /// <summary>The run ended (crash, time up, abort).</summary>
        public event Action<RunSession> RunEnded;

        /// <summary>Asked when a player run crashes. Return true to hold the run (RunEnded is not raised)
        /// until <see cref="Revive"/> or <see cref="EndHeldRun"/> is called. Used for admin revives.</summary>
        public Func<RunSession, bool> OfferRevive;
        /// <summary>A crash is waiting for the revive choice.</summary>
        public event Action<RunSession> ReviveOffered;
        /// <summary>The held crash was undone; the run carries on.</summary>
        public event Action<RunSession> Revived;
        public bool HoldingCrash { get; private set; }

        RunnerState prev, curr;
        readonly Autopilot autopilot = new Autopilot { Reaction = 0.02 };

        void Awake()
        {
            Time.fixedDeltaTime = (float)RunnerMotor.FixedDt; // also set in Project Settings > Time
            if (input == null) input = GetComponent<RunnerInput>();
        }

        /// <summary>Start a run on the server's seed + config (from POST /runs/start).</summary>
        public void BeginRun(int seed, GameConfig config, RunMode mode)
        {
            CancelInvoke(nameof(BeginDemo)); // a queued demo restart must never replace a real run
            Session = new RunSession(seed, config ?? new GameConfig());
            Session.Begin();
            HoldingCrash = false;
            Mode = mode;
            Paused = false;
            Time.timeScale = 1f;
            if (input != null) { input.Clear(); input.enabled = mode == RunMode.Player; }
            prev = curr = Session.Motor.State;
            Apply(curr);
            RunStarted?.Invoke(Session);
        }

        public void BeginDemo() => BeginRun(UnityEngine.Random.Range(1, int.MaxValue), GameConfig.Default(), RunMode.Demo);

        /// <summary>Menu view: the runner stands still at the start of a street (nothing moves, nothing is reported).</summary>
        public void ShowIdle()
        {
            CancelInvoke(nameof(BeginDemo));
            Session = new RunSession(7, GameConfig.Default()); // never begun: the motor stays at the start line
            HoldingCrash = false;
            Mode = RunMode.Idle;
            Paused = false;
            Time.timeScale = 1f;
            if (input != null) { input.Clear(); input.enabled = false; }
            prev = curr = Session.Motor.State;
            Apply(curr);
            RunStarted?.Invoke(Session);
        }

        /// <summary>Freeze the run (app in background, pause button). Run time stops too.</summary>
        public void SetPaused(bool paused)
        {
            Paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (input != null) input.Clear();
        }

        /// <summary>Carry on from the crash spot.</summary>
        public void Revive()
        {
            if (!HoldingCrash || Session == null) return;
            HoldingCrash = false;
            if (!Session.Revive()) { RunEnded?.Invoke(Session); return; }
            if (input != null) input.Clear();
            prev = curr = Session.Motor.State;
            Revived?.Invoke(Session);
        }

        /// <summary>No revive: the held crash ends the run as normal.</summary>
        public void EndHeldRun()
        {
            if (!HoldingCrash || Session == null) return;
            HoldingCrash = false;
            RunEnded?.Invoke(Session);
        }

        /// <summary>End the current run now (player quit). Still produces a report.</summary>
        public void Abort()
        {
            if (Session == null || Session.Ended) return;
            Session.Abort();
            Dispatch();
        }

        void FixedUpdate()
        {
            if (Session == null || Paused || Session.Ended || Mode == RunMode.Idle) return;

            if (Mode == RunMode.Player && input != null)
                for (var a = input.Dequeue(); a != RunnerAction.None; a = input.Dequeue()) Session.Apply(a);
            else if (Mode == RunMode.Demo)
                Session.Apply(autopilot.Decide(Session));

            prev = curr;
            Session.Step();
            curr = Session.Motor.State;
            Dispatch();
        }

        void Dispatch()
        {
            var events = Session.Events;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                RunEvent?.Invoke(e);
            }
            events.Clear();
            if (Session.Ended)
            {
                if (Mode == RunMode.Player && !HoldingCrash && OfferRevive != null && OfferRevive(Session))
                {
                    HoldingCrash = true;
                    if (input != null) input.Clear();
                    ReviveOffered?.Invoke(Session);
                    return;
                }
                RunEnded?.Invoke(Session);
                if (Mode == RunMode.Demo) Invoke(nameof(BeginDemo), 1.5f); // attract mode loops
            }
        }

        void Update()
        {
            if (Session == null) return;
            float k = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            Apply(Session.Ended || Paused ? curr : RunnerState.Lerp(prev, curr, k));
        }

        void Apply(in RunnerState s)
        {
            Visual = s;
            transform.position = new Vector3((float)s.X, (float)s.Y, (float)s.Z);
        }

        void OnDisable() { if (Time.timeScale != 1f && !Paused) Time.timeScale = 1f; }
    }
}
