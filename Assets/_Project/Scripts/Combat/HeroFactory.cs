using AIArena.Data;

namespace AIArena.Combat
{
    /// <summary>
    /// Factory Pattern creating the matching IClassBehavior strategy and configuring HeroUnit.
    /// </summary>
    public static class HeroFactory
    {
        public static IClassBehavior CreateBehavior(HeroClassType classType)
        {
            return classType switch
            {
                HeroClassType.Warrior => new WarriorBehavior(),
                HeroClassType.Mage => new MageBehavior(),
                HeroClassType.Archer => new ArcherBehavior(),
                HeroClassType.Paladin => new PaladinBehavior(),
                _ => new WarriorBehavior()
            };
        }

        public static void ConfigureHeroClass(HeroUnit unit, HeroClassConfig config)
        {
            if (unit == null || config == null) return;
            unit.AssignClass(config, CreateBehavior(config.ClassType));
        }
    }
}
