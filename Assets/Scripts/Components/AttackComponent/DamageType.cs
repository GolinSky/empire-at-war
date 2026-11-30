namespace EmpireAtWar.Components.AttackComponent
{
    public enum DamageType
    {
        Laser = 0,
        PointDefense = 1,
        Turbolaser = 2,
        Ion = 4,
        /// <summary>Missiles: long-range artillery that pierces shields; best against cruisers and capitals.</summary>
        Missile = 5,
        ProtonTorpedo = 6,
        Beam = 7,
        IonCannon = 8,
        HypervelocityGun = 9,
        PlasmaCannon = 10,
        MassDriver = 11,
        CompositeBeam = 12,
        /// <summary>Strikecraft guns: strong against fighters, bombers and interceptors, weak against every ship.</summary>
        FighterLaser = 13,
        /// <summary>Interceptor guns: best against bombers, weaker than fighter guns against fighters and ships.</summary>
        InterceptorLaser = 14,
        /// <summary>Hero strikecraft guns: beat every squadron, hurt corvettes, and hit other heroes at half damage.</summary>
        HeroLaser = 15,
        /// <summary>Precision ability damage: bypasses shields and hardpoints to strike the hull directly.</summary>
        PrecisionStrike = 16,
        /// <summary>Xyston superlaser: neutral matrix row; SuperlaserSettings applies its own per-class damage scale.</summary>
        Superlaser = 17,
        /// <summary>Seismic Charge shockwave: double damage to shields, full hull damage to every class but heroes.</summary>
        SeismicCharge = 18,
    }
}
