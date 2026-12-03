using System;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Clean, deterministic Finite State Machine controller.
    /// </summary>
    public sealed class StateMachine
    {
        public IState CurrentState { get; private set; }
        public event Action<IState, IState> OnStateChanged;

        public void ChangeState(IState nextState)
        {
            if (nextState == null || ReferenceEquals(CurrentState, nextState))
            {
                return;
            }

            IState previous = CurrentState;
            previous?.OnExit();
            CurrentState = nextState;
            CurrentState.OnEnter();
            OnStateChanged?.Invoke(previous, CurrentState);
        }

        public void Tick(float deltaTime)
        {
            CurrentState?.OnTick(deltaTime);
        }

        public void Stop()
        {
            CurrentState?.OnExit();
            CurrentState = null;
        }
    }
}
