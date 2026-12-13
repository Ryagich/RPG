using System.Collections.Generic;
using StateMachine.Graph;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine
{
    public class StateMachine
    {
        private readonly StateMachineGraph graph;
        private readonly StateMachineContext context;
        private readonly HashSet<State> reportedInvalidTargets = new();

        public StateMachine(StateMachineGraph graph, StateMachineContext context)
        {
            this.graph = graph;
            this.context = context ?? new StateMachineContext();
        }

        public State CurrentState { get; private set; }

        public void Start()
        {
            SetState(graph != null ? graph.GetEntryState() : null);
        }

        public void Tick(float deltaTime)
        {
            if (CurrentState == null)
            {
                return;
            }

            context.DeltaTime = deltaTime;
            context.ElapsedTime += deltaTime;

            if (CurrentState.Behaviours != null)
            {
                foreach (BaseBehaviour behaviour in CurrentState.Behaviours)
                {
                    behaviour?.Logic(context);
                }
            }

            if (CurrentState.Transitions == null)
            {
                return;
            }

            foreach (Transition transition in CurrentState.Transitions)
            {
                if (transition == null || !transition.CanTransition(context))
                {
                    continue;
                }

                // Resolve control nodes before executing transition actions. An incomplete
                // exit, empty subgraph or control-node cycle must not consume a transition.
                if (!TryResolveState(transition.TargetState, out State target))
                {
                    ReportInvalidTarget(transition.TargetState);
                    continue;
                }

                reportedInvalidTargets.Remove(transition.TargetState);

                if (transition.ActionOnTransitions != null)
                {
                    foreach (ActionOnTransitionBase action in transition.ActionOnTransitions)
                    {
                        action?.DoAction(context);
                    }
                }

                ChangeState(target, transition.TargetState != target);
                return;
            }
        }

        public void SetState(State state)
        {
            State target = state;
            if (state != null && !TryResolveState(state, out target))
            {
                ReportInvalidTarget(state);
                return;
            }

            if (state != null) reportedInvalidTargets.Remove(state);
            ChangeState(target, state != target);
        }

        private static bool TryResolveState(State state, out State target)
        {
            if (state is not StateMachineSubgraphState && state is not StateMachineExitState)
            {
                target = state;
                return target != null;
            }

            var visited = new HashSet<State>();
            while (state is StateMachineSubgraphState || state is StateMachineExitState)
            {
                if (!visited.Add(state))
                {
                    target = null;
                    return false;
                }

                state = state is StateMachineSubgraphState subgraph
                    ? subgraph.Graph != null ? subgraph.Graph.GetEntryState() : null
                    : ((StateMachineExitState)state).TargetState;
            }

            target = state;
            return target != null;
        }

        private void ReportInvalidTarget(State target)
        {
            if (target != null && reportedInvalidTargets.Add(target))
            {
                Debug.LogWarning($"State machine cannot resolve '{target.name}': the subgraph has no entry, an exit has no target, or control nodes form a cycle.");
            }
        }

        private void ChangeState(State state, bool reenter)
        {
            if (CurrentState == state && !reenter)
            {
                return;
            }

            if (CurrentState?.Behaviours != null)
            {
                foreach (BaseBehaviour behaviour in CurrentState.Behaviours)
                {
                    behaviour?.Exit(context);
                }
            }

            CurrentState = state;

            if (CurrentState == null)
            {
                return;
            }

            if (CurrentState.Behaviours != null)
            {
                foreach (BaseBehaviour behaviour in CurrentState.Behaviours)
                {
                    behaviour?.Enter(context);
                }
            }

            if (CurrentState.Transitions == null)
            {
                return;
            }

            foreach (Transition transition in CurrentState.Transitions)
            {
                if (transition?.Conditions == null)
                {
                    continue;
                }

                foreach (BaseCondition condition in transition.Conditions)
                {
                    condition?.Enter(context);
                }
            }
        }
    }
}
