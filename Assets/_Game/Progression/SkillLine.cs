namespace Raid
{
    // Wire IDs reserve 16 slots for each line, including the unique module in each sector.
    public enum SkillLine
    {
        Reel = 0, Cable, Damper, Tip, SyncPull, HarpoonModule,
        Oxygen = 6, Seal, Pressure, Armor, EmergencyAir, ExpeditionSuit,
        Fins = 12, SwimStart, SwimmingTurn, CargoCarry, TugStability, HydroDash,
        Hull = 18, Searchlights, Airlock, Scanner, Medical, DeepVessel,
        Cage = 24, Winch, Reservoir, CargoDefense, Pockets, Industrial,
        Separator = 30, Biomass, Chitin, Scrap, Electronics, WasteFree,
        Nutrition = 36, SmallRation, LargeRation, Satiety, Carryover, PreparedRation,
        GoshaAutonomy = 42, GoshaSpeed, GoshaClaws, GoshaScent, GoshaDelivery, GoshaHarvest,
        Brake = 48, ReleaseCooldown = 49, HarpoonRange = 50, HarpoonResistance = 51,
        HarpoonPierce = 52, ReleaseTension = 53, SecondWind = 54, SuitCloak = 55,
        UniversalPocket = 56, OxygenSurge = 57, SuitLining = 58, CatchStack = 59,
        FlashRange = 60, FlashWidth = 61, PersonalMagnet = 62, ShipOxygen = 63,
        Floodlights = 64, HoistAuto = 65, HoistCages = 66, GoshaHelpers = 67,
        TechDynamiteUnlock = 68, TechDynamiteLimit = 69, TechDynamiteRange = 70, TechDynamiteQuality = 71,
        TechDynamiteGentle = 72, TechVacuumUnlock = 73, TechVacuumSpeed = 74, TechVacuumCapacity = 75,
        TechVacuumAuto = 76, TechNetUnlock = 77, TechNetCapacity = 78, TechNetRange = 79,
        TechNetReinforced = 80, TechNetAuto = 81, TechNetCompact = 82, TechNetDelivery = 83,
        TechTrapUnlock = 84, TechTrapSpeed = 85, TechTrapCapacity = 86, TechTrapLimit = 87,
        TechTrapDelivery = 88, TechLureUnlock = 89, TechLureRange = 90, TechLureQuality = 91,
        TechLureSelect = 92, TechLureAuto = 93, TechMonsterUnlock = 94, TechMonsterReinforced = 95,
        TechMonsterBait = 96, TechMonsterCompact = 97, TechMonsterDelivery = 98, TechMonsterAuto = 99,
        TechMagnetUnlock = 100, TechMagnetRange = 101, TechMagnetCapacity = 102, TechMagnetAuto = 103,
        TechOxygenUnlock = 104, TechOxygenCapacity = 105, TechOxygenSpeed = 106, TechOxygenRegen = 107,
        TechMailUnlock = 108, TechMailCapacity = 109, TechMailSpeed = 110,
        ProcessingSpeed = 111, ProcessorRepair = 112
    }
}
