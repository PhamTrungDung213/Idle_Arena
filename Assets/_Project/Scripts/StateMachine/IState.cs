namespace AIArena.StateMachine
{
    /// <summary>
    /// Contract for all Finite State Machine states (Section phases, combat turns, visual states).
    /// </summary>
    public interface IState
    {
        string StateName { get; }
        void OnEnter();
        void OnTick(float deltaTime);
        void OnExit();
    }
}
