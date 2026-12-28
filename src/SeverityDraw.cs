//  Optional random variation of dNBR around the mean predicted by the site mortality model.
using System;
using System.Collections.Generic;
using Landis.SpatialModeling;

namespace Landis.Extension.SocialClimateFire
{
    /// <summary>
    /// Draws a burned site's dNBR from a Gamma distribution with the predicted mean and the shape
    /// SiteMortalityGammaShape.  A part of the draw can be shared by the whole fire
    /// (SiteMortalityFireShare) and the rest correlated with the neighbors that already burned in
    /// the same fire (exponential in distance, SiteMortalityPatchRange in m).  Both work on a
    /// standard normal deviate that is then turned into the Gamma value, so the overall
    /// distribution of draws stays that Gamma.
    /// </summary>
    public static class SeverityDraw
    {
        private static ISiteVar<double> deviate;  // the site part of the draw, of this year's fires
        private static readonly List<int> rowStep = new List<int> { -1, 1, 0, 0, -1, -1, 1, 1 };
        private static readonly List<int> colStep = new List<int> { 0, 0, -1, 1, -1, 1, -1, 1 };

        public static bool Enabled { get { return PlugIn.Parameters.SiteMortalityGammaShape > 0; } }

        //---------------------------------------------------------------------
        /// <summary>A standard normal random number.</summary>
        public static double Normal()
        {
            double u = 1.0 - PlugIn.ModelCore.GenerateUniform();  // in (0, 1]
            return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * PlugIn.ModelCore.GenerateUniform());
        }

        //---------------------------------------------------------------------
        /// <summary>The dNBR of a site: fireDeviate is the fire's own standard normal number.</summary>
        public static double Draw(ActiveSite site, double mean, double fireDeviate)
        {
            double share = PlugIn.Parameters.SiteMortalityFireShare;
            double own = SiteDeviate(site);
            if (!(mean > 0))
                return 0.0;
            double z = Math.Sqrt(share) * fireDeviate + Math.Sqrt(1.0 - share) * own;
            double shape = PlugIn.Parameters.SiteMortalityGammaShape;
            return InverseGamma(shape, NormalCdf(z)) * mean / shape;
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// A standard normal number for the site, given those of its neighbors that already burned in
        /// this fire (simple kriging on up to 8 neighbors).  Where holes in a fire are filled
        /// (BurningSitesThreshold), the burned sites around a hole may have been drawn independently of
        /// each other, so all burned sites up to 3 cells away are used: 8 neighbors give too little variance.
        /// </summary>
        private static double SiteDeviate(ActiveSite site)
        {
            if (deviate == null)
            {
                deviate = PlugIn.ModelCore.Landscape.NewSiteVar<double>();
                if (PlugIn.Parameters.BurningSitesThreshold > 0)
                    for (int row = -3; row <= 3; row++)
                        for (int col = -3; col <= 3; col++)
                            if (Math.Abs(row) > 1 || Math.Abs(col) > 1)
                            {
                                rowStep.Add(row);
                                colStep.Add(col);
                            }
            }
            double range = PlugIn.Parameters.SiteMortalityPatchRange / PlugIn.ModelCore.CellLength;
            double expected = 0.0, explained = 0.0;
            if (range > 0)
            {
                double[] value = new double[rowStep.Count];
                int[] k = new int[rowStep.Count];
                int n = 0;
                for (int i = 0; i < rowStep.Count; i++)
                {
                    Site neighbor = site.GetNeighbor(new RelativeLocation(rowStep[i], colStep[i]));
                    //  A site gets its event ID at the end of its severity calculation.
                    if (neighbor != null && neighbor.IsActive && SiteVars.EventID[neighbor] == PlugIn.EventID)
                    {
                        value[n] = deviate[neighbor];
                        k[n++] = i;
                    }
                }
                if (n > 0)
                {
                    double[,] a = new double[n, n];
                    double[] c = new double[n];
                    for (int i = 0; i < n; i++)
                    {
                        c[i] = Correlation(rowStep[k[i]], colStep[k[i]], range);
                        for (int j = 0; j < n; j++)
                            a[i, j] = Correlation(rowStep[k[i]] - rowStep[k[j]], colStep[k[i]] - colStep[k[j]], range);
                    }
                    double[] w = Solve(a, c);
                    for (int i = 0; i < n; i++)
                    {
                        expected += w[i] * value[i];
                        explained += w[i] * c[i];
                    }
                }
            }
            deviate[site] = expected + Math.Sqrt(Math.Max(1.0 - explained, 0.0)) * Normal();
            return deviate[site];
        }

        private static double Correlation(int rows, int cols, double range)
        {
            return Math.Exp(-Math.Sqrt(rows * rows + cols * cols) / range);
        }

        /// <summary>Solves a w = c for a symmetric positive definite a (Cholesky).</summary>
        private static double[] Solve(double[,] a, double[] c)
        {
            int n = c.Length;
            double[] w = (double[])c.Clone();
            for (int j = 0; j < n; j++)
            {
                for (int m = 0; m < j; m++)
                    a[j, j] -= a[j, m] * a[j, m];
                a[j, j] = Math.Sqrt(a[j, j]);
                for (int i = j + 1; i < n; i++)
                {
                    for (int m = 0; m < j; m++)
                        a[i, j] -= a[i, m] * a[j, m];
                    a[i, j] /= a[j, j];
                }
            }
            for (int i = 0; i < n; i++)
            {
                for (int m = 0; m < i; m++)
                    w[i] -= a[i, m] * w[m];
                w[i] /= a[i, i];
            }
            for (int i = n - 1; i >= 0; i--)
            {
                for (int m = i + 1; m < n; m++)
                    w[i] -= a[m, i] * w[m];
                w[i] /= a[i, i];
            }
            return w;
        }

        //---------------------------------------------------------------------
        public static double NormalCdf(double z)
        {
            double p = 0.5 * GammaCdf(0.5, 0.5 * z * z);
            return z < 0 ? 0.5 - p : 0.5 + p;
        }

        /// <summary>The regularized lower incomplete gamma function P(a, x).</summary>
        public static double GammaCdf(double a, double x)
        {
            if (x <= 0)
                return 0.0;
            double front = Math.Exp(a * Math.Log(x) - x - LogGamma(a));
            if (x < a + 1.0)
            {
                double term = 1.0 / a, sum = term;
                for (int i = 1; i < 1000 && term > sum * 1e-15; i++)
                {
                    term *= x / (a + i);
                    sum += term;
                }
                return Math.Min(front * sum, 1.0);
            }
            double b = x + 1.0 - a, c = 1e300, d = 1.0 / b, h = d;
            for (int i = 1; i < 1000; i++)
            {
                double an = -i * (i - a);
                b += 2.0;
                d = 1.0 / (an * d + b);
                c = b + an / c;
                h *= d * c;
                if (Math.Abs(d * c - 1.0) < 1e-15)
                    break;
            }
            return 1.0 - front * h;
        }

        /// <summary>The value x with P(a, x) = p, by bisection.</summary>
        public static double InverseGamma(double a, double p)
        {
            double low = 0.0, high = a + 10.0;
            while (GammaCdf(a, high) < p && high < 1e6)
                high *= 2.0;
            for (int i = 0; i < 60; i++)
            {
                double middle = 0.5 * (low + high);
                if (GammaCdf(a, middle) < p)
                    low = middle;
                else
                    high = middle;
            }
            return 0.5 * (low + high);
        }

        /// <summary>Lanczos approximation of ln Gamma(x), x > 0.</summary>
        private static double LogGamma(double x)
        {
            double[] g = { 76.18009172947146, -86.50532032941677, 24.01409824083091, -1.231739572450155, 0.1208650973866179e-2, -0.5395239384953e-5 };
            double t = x + 5.5;
            t -= (x + 0.5) * Math.Log(t);
            double sum = 1.000000000190015;
            for (int i = 0; i < 6; i++)
                sum += g[i] / (x + 1.0 + i);
            return -t + Math.Log(2.5066282746310005 * sum / x);
        }
    }
}
