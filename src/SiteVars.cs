//  Authors:  Robert M. Scheller, Alec Kretchun, Vincent Schuster

using Landis.Library.UniversalCohorts;
using Landis.SpatialModeling;
using System;
using System.Security.Policy;

namespace Landis.Extension.SocialClimateFire
{
    public static class SiteVars
    {
        private static ISiteVar<FireEvent> eventVar;
        private static ISiteVar<int> timeOfLastFire;
        private static ISiteVar<double> lightningFireWeight;
        private static ISiteVar<double> rxFireWeight;
        private static ISiteVar<double> accidentalFireWeight;
        private static ISiteVar<int> typeOfIginition;
        private static ISiteVar<byte> intensity;
        private static ISiteVar<ushort> dayOfFire;
        private static ISiteVar<bool> disturbed;
        private static ISiteVar<ushort> groundSlope;
        private static ISiteVar<ushort> uphillSlopeAzimuth;
        private static ISiteVar<double> clay;
        private static ISiteVar<SiteCohorts> cohorts;
        private static ISiteVar<double> doubleFineFuels;
        private static ISiteVar<Pool> poolFineFuels;
        private static ISiteVar<double> densityFineFuels;
        private static ISiteVar<double> coarseFuels;
        private static ISiteVar<double> litterPool;
        private static ISiteVar<double> fwdPool;
        private static ISiteVar<double> cwd1Pool;
        private static ISiteVar<double> cwd2Pool;
        private static ISiteVar<double> cwd3Pool;
        private static bool warnedNoDeadBiomass = false;
        private static ISiteVar<bool> crownFire;
        private static ISiteVar<int> specialDeadWood;  // potential snags, specifically
        private static ISiteVar<int> biomassKilled;
        private static ISiteVar<double> spreadProbablity;

        private static ISiteVar<int> lightningSuppressionIndex;
        private static ISiteVar<int> rxSuppressionIndex;
        private static ISiteVar<int> accidentalSuppressionIndex;

        public static ISiteVar<double> SmolderConsumption;
        public static ISiteVar<double> FlamingConsumption;
        public static ISiteVar<int> HarvestTime;
        public static ISiteVar<int> EventID;
        public static ISiteVar<int> RxZones;
        public static ISiteVar<double> ClimaticWaterDeficit;
        public static ISiteVar<double> PotentialEvapotranspiration;
        public static ISiteVar<int> DNBR;
        public static ISiteVar<double> siteLadderFuelBiomass;
        public static ISiteVar<double> siteEWS;
        public static ISiteVar<double> LadderFuels;  // capped at MaximumLadderFuels
        public static ISiteVar<double> TreeFuels;    // all live cohort biomass, capped at MaximumLadderFuels

        //---------------------------------------------------------------------

        public static void Initialize()
        {

            InitializeDisturbances();
            cohorts = PlugIn.ModelCore.GetSiteVar<SiteCohorts>("Succession.UniversalCohorts");
            
            eventVar = PlugIn.ModelCore.Landscape.NewSiteVar<FireEvent>(InactiveSiteMode.DistinctValues);
            timeOfLastFire = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            DNBR = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            intensity = PlugIn.ModelCore.Landscape.NewSiteVar<byte>();
            spreadProbablity = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            dayOfFire = PlugIn.ModelCore.Landscape.NewSiteVar<ushort>();

            siteLadderFuelBiomass = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            siteEWS = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            crownFire = PlugIn.ModelCore.Landscape.NewSiteVar<bool>();
            LadderFuels = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            TreeFuels = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            
            groundSlope = PlugIn.ModelCore.Landscape.NewSiteVar<ushort>();
            uphillSlopeAzimuth = PlugIn.ModelCore.Landscape.NewSiteVar<ushort>();
            clay = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            lightningFireWeight = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            rxFireWeight = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
            accidentalFireWeight = PlugIn.ModelCore.Landscape.NewSiteVar<double>();

            lightningSuppressionIndex = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            rxSuppressionIndex = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            accidentalSuppressionIndex = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            typeOfIginition = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            disturbed = PlugIn.ModelCore.Landscape.NewSiteVar<bool>();
            specialDeadWood = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            biomassKilled = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            EventID = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            RxZones = PlugIn.ModelCore.Landscape.NewSiteVar<int>();

            SmolderConsumption = PlugIn.ModelCore.GetSiteVar<double>("Succession.SmolderConsumption");
            FlamingConsumption = PlugIn.ModelCore.GetSiteVar<double>("Succession.FlamingConsumption");
            ClimaticWaterDeficit = PlugIn.ModelCore.GetSiteVar<double>("Succession.CWD");
            PotentialEvapotranspiration = PlugIn.ModelCore.GetSiteVar<double>("Succession.PET");
            HarvestTime = PlugIn.ModelCore.GetSiteVar<int>("Harvest.TimeOfLastEvent");

            PlugIn.ModelCore.RegisterSiteVar(SiteVars.Intensity, "Fire.Severity");
            PlugIn.ModelCore.RegisterSiteVar(SiteVars.TimeOfLastFire, "Fire.TimeOfLastEvent");
        }

        //---------------------------------------------------------------------

        /// <summary>
        /// Initializes for disturbances.
        /// </summary>
        public static void InitializeDisturbances()
        {
            // Density Succession: fuels come from its dead biomass pools (g m-2).  Fine fuels are
            // the litter pool; coarse fuels are the woody debris pools (FWD + CWD1-3).  Density
            // Succession also registers "Succession.FineFuels", but that is not a fuel pool, so
            // the pools are checked first.  The values are read at the start of each year.
            litterPool = PlugIn.ModelCore.GetSiteVar<double>("Succession.Litter_Pool");
            if (litterPool != null)
            {
                fwdPool = PlugIn.ModelCore.GetSiteVar<double>("Succession.FWD_Pool");
                cwd1Pool = PlugIn.ModelCore.GetSiteVar<double>("Succession.CWD1_Pool");
                cwd2Pool = PlugIn.ModelCore.GetSiteVar<double>("Succession.CWD2_Pool");
                cwd3Pool = PlugIn.ModelCore.GetSiteVar<double>("Succession.CWD3_Pool");
                if (densityFineFuels == null)
                    densityFineFuels = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
                doubleFineFuels = densityFineFuels;
                if (coarseFuels == null)
                    coarseFuels = PlugIn.ModelCore.Landscape.NewSiteVar<double>();

                double totalDeadBiomass = 0.0;
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                {
                    densityFineFuels[site] = litterPool[site];
                    coarseFuels[site] = PoolValue(fwdPool, site) + PoolValue(cwd1Pool, site)
                                      + PoolValue(cwd2Pool, site) + PoolValue(cwd3Pool, site);
                    totalDeadBiomass += densityFineFuels[site] + coarseFuels[site];
                }
                if (totalDeadBiomass <= 0.0 && PlugIn.ModelCore.CurrentTime > 0 && !warnedNoDeadBiomass)
                {
                    PlugIn.ModelCore.UI.WriteLine("   NOTE: The Density Succession dead biomass pools are empty, so fine and coarse fuels are zero.  Add DeadBiomassParameters to the Density Succession input file to model fuels.");
                    warnedNoDeadBiomass = true;
                }
                return;
            }

            doubleFineFuels = PlugIn.ModelCore.GetSiteVar<double>("Succession.FineFuels");

            // RMS:  Fine fuels to connect to NECN (.FineFuels) vs PnET or Biomass Succession (.Litter)
            if (doubleFineFuels != null)  // NECN
            {
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                    SiteVars.FineFuels[site] = SiteVars.doubleFineFuels[site];
            }
            else  // PnET or Biomass Succession
            {
                poolFineFuels = PlugIn.ModelCore.GetSiteVar<Pool>("Succession.Litter");
                doubleFineFuels = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                    SiteVars.FineFuels[site] = SiteVars.poolFineFuels[site].Mass;
            }

        }

        private static double PoolValue(ISiteVar<double> pool, ActiveSite site)
        {
            return pool == null ? 0.0 : pool[site];
        }

        //---------------------------------------------------------------------

        /// <summary>
        /// Ladder fuels (biomass of ladder fuel species no older than LadderFuelMaxAge) and tree
        /// fuels (biomass of all live cohorts) at every site for the year's fires, both capped at
        /// MaximumLadderFuels.  Tree fuels take the place of ladder fuels where a crown fire burns.
        /// </summary>
        public static void CalculateLadderAndTreeFuels()
        {
            double maxLadderFuels = PlugIn.Parameters.MaxLadderFuels;
            foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
            {
                double ladder = 0.0;
                double tree = 0.0;
                SiteCohorts siteCohorts = Cohorts[site];
                if (siteCohorts != null)
                {
                    foreach (ISpeciesCohorts speciesCohorts in siteCohorts)
                        foreach (ICohort cohort in speciesCohorts)
                        {
                            if (PlugIn.Parameters.LadderFuelSpeciesList.Contains(cohort.Species) && cohort.Data.Age <= PlugIn.Parameters.LadderFuelMaxAge)
                                ladder += cohort.Data.Biomass;
                            //  [JS] For now, all live tree biomass is crown fuel, as for ladder fuels.  This
                            //  could be changed to the part of the biomass subject to combustion.
                            tree += cohort.Data.Biomass;
                        }
                }
                LadderFuels[site] = Math.Min(ladder, maxLadderFuels);
                TreeFuels[site] = Math.Min(tree, maxLadderFuels);
            }
        }

        //---------------------------------------------------------------------
        public static ISiteVar<double> LightningFireWeight
        {
            get
            {
                return lightningFireWeight;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<double> RxFireWeight
        {
            get
            {
                return rxFireWeight;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<double> AccidentalFireWeight
        {
            get
            {
                return accidentalFireWeight;
            }
        }

        //---------------------------------------------------------------------
        public static ISiteVar<int> LightningSuppressionIndex
        {
            get
            {
                return lightningSuppressionIndex;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<int> RxSuppressionIndex
        {
            get
            {
                return rxSuppressionIndex;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<int> AccidentalSuppressionIndex
        {
            get
            {
                return accidentalSuppressionIndex;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<double> SpreadProbability
        {
            get
            {
                return spreadProbablity;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<double> FineFuels
        {
            get
            {
                return doubleFineFuels;
            }
            set
            {
                doubleFineFuels = value;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<int> TypeOfIginition
        {
            get
            {
                return typeOfIginition;
            }
        }
        //---------------------------------------------------------------------


        public static ISiteVar<int> TimeOfLastFire
        {
            get {
                return timeOfLastFire;
            }
        }

        //---------------------------------------------------------------------
        public static ISiteVar<byte> Intensity
        {
            get
            {
                return intensity;
            }
        }

        ////---------------------------------------------------------------------
        //public static ISiteVar<int> Mortality
        //{
        //    get
        //    {
        //        return dNBR;
        //    }
        //}
        //---------------------------------------------------------------------
        public static ISiteVar<ushort> DayOfFire
        {
            get
            {
                return dayOfFire;
            }
        }
        //---------------------------------------------------------------------

        public static ISiteVar<bool> Disturbed
        {
            get {
                return disturbed;
            }
        }
        //---------------------------------------------------------------------
        
        public static ISiteVar<ushort> GroundSlope
        {
            get {
                return groundSlope;
            }
        }
        //---------------------------------------------------------------------

        public static ISiteVar<ushort> UphillSlopeAzimuth
        {
            get {
                return uphillSlopeAzimuth;
            }
        }
        //---------------------------------------------------------------------

        public static ISiteVar<double> Clay
        {
            get
            {
                return clay;
            }
        }
        //---------------------------------------------------------------------
        public static ISiteVar<int> StandingDeadWood
        {
            get
            {
                return specialDeadWood;
            }
        }

        public static ISiteVar<int> BiomassKilled
        {
            get
            {
                return biomassKilled;
            }
        }
        //---------------------------------------------------------------------
        //public static ISiteVar<ushort> SiteWindSpeed
        //{
        //    get
        //    {
        //        return siteWindSpeed;
        //    }
        //}

        ////---------------------------------------------------------------------
        //public static ISiteVar<ushort> SiteWindDirection
        //{
        //    get
        //    {
        //        return siteWindDirection;
        //    }
        //}

        //---------------------------------------------------------------------

        public static ISiteVar<SiteCohorts> Cohorts
        {
            get
            {
                return cohorts;
            }
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Coarse fuels (g m-2): Density Succession's FWD and CWD pools.  Null with other
        /// succession extensions.
        /// </summary>
        public static ISiteVar<double> CoarseFuels
        {
            get
            {
                return coarseFuels;
            }
        }

        //---------------------------------------------------------------------
        /// <summary>True at sites that burned as a crown fire this year.</summary>
        public static ISiteVar<bool> CrownFire
        {
            get
            {
                return crownFire;
            }
        }

    }
}
