---
title: "Fitting Social Climate Fire (SCRPPLE) mortality parameters"
output: github_document
---

This notebook shows how to put field and remote sensing data together to fit the
Social Climate Fire mortality parameters: the site mortality (dNBR) model and the cohort
mortality model. Original example by ZJ Robbins (2021); updated in December 2026 for
Social Climate Fire DS on LANDIS-II v8 with Density Succession. No warranty on parameters:
this is a teaching example.

Changes from the 2021 version:

* Predictors are built exactly as the extension builds them (see "Predictor units"), with
  all of the extension's site mortality terms (B0 to B8) and its three link functions.
* PET is annual PET in **mm**. Density Succession v3 (LANDIS-II v8, Climate Library v6)
  gives the previous year's PET in mm; the v7 SCRAPPLE-DS summed the Climate Library's
  monthly PET in cm. `convert_pet_cm_to_mm()` rescales parameters fitted with cm.
* Cohort mortality uses bark thickness from DBH (`BarkThicknessCoefficient` x DBH), the
  way the extension does it for Density Succession cohorts, and writes that column for the
  species table.
* `raster` is replaced by `terra`.




``` r
suppressPackageStartupMessages(library(terra))
```

### Predictor units

The extension computes the site mortality linear predictor as

lp = B0 + B1 Clay + B2 PET + B3 EffectiveWindSpeed + B4 CWD + B5 FineFuelFraction +
B6 LadderFuels + B7 FWI + B8 CoarseFuelFraction

and dNBR = 1 / lp (inverse link), lp (identity link) or exp(lp) (log link), capped at 2000
for identity and log. The data must use the same units:

| Column | SCRPPLE term | Units |
|---|---|---|
| `Clay` | B1 | soil clay, as in the ClayMap |
| `PET` | B2 | previous year's annual PET, **mm** |
| `Eff_Windspeed` | B3 | effective wind speed on the day of the fire |
| `Climatic_Water_Deficit` | B4 | climatic water deficit, as in the input map or TimeZeroCWD |
| `FineFuels` | B5 | g m-2 of fine fuels (Density: litter + FWD), divided by `MaximumFineFuels` and capped at 1 |
| `LadderFuels` | B6 | g m-2 of ladder fuels |
| `FWI` | B7 | fire weather index |
| `CoarseFuels` | B8 | g m-2 of coarse fuels (Density: CWD1-3), divided by `MaximumCoarseFuels` and capped at 1 |

Columns that a data set lacks are left out of the fit and written as 0.


``` r
site_terms <- c(B1 = 'Clay', B2 = 'PET', B3 = 'Eff_Windspeed', B4 = 'Climatic_Water_Deficit',
                B5 = 'FineFuelFraction', B6 = 'LadderFuels', B7 = 'FWI', B8 = 'CoarseFuelFraction')

# Fuel fractions as the extension computes them
fuel_fractions <- function(d, MaximumFineFuels = NA, MaximumCoarseFuels = NA) {
  if ('FineFuels' %in% names(d) && !is.na(MaximumFineFuels))
    d$FineFuelFraction <- pmin(d$FineFuels / MaximumFineFuels, 1)
  if ('CoarseFuels' %in% names(d) && !is.na(MaximumCoarseFuels))
    d$CoarseFuelFraction <- pmin(d$CoarseFuels / MaximumCoarseFuels, 1)
  d
}

# Fits dNBR (or RdNBR) against the site predictors present in d.
#   link: 'inverse' (Gamma, the extension's default), 'identity' or 'log'
#   family: an error distribution; by default Gamma for inverse and log, gaussian for identity
fit_site_mortality <- function(d, response = 'RDNBR', link = c('inverse', 'identity', 'log'), family = NULL) {
  link <- match.arg(link)
  if (is.null(family))
    family <- if (link == 'identity') gaussian(link = 'identity') else Gamma(link = link)
  terms <- site_terms[site_terms %in% names(d)]
  f <- reformulate(unname(terms), response = response)
  d <- d[complete.cases(d[, c(response, terms)]) & d[[response]] > 0, ]
  m <- glm(f, family = family, data = d)
  attr(m, 'scrpple_link') <- link
  m
}

# The SCRPPLE input lines for a fitted site mortality model
site_mortality_parameters <- function(m) {
  b <- coef(m)
  p <- setNames(rep(0, 9), paste0('SiteMortalityB', 0:8))
  p['SiteMortalityB0'] <- b[['(Intercept)']]
  for (k in names(site_terms))
    if (site_terms[[k]] %in% names(b)) p[paste0('SiteMortality', k)] <- b[[site_terms[[k]]]]
  c(sprintf('SiteMortalityLink %s', attr(m, 'scrpple_link')),
    sprintf('%-16s %s', names(p), formatC(p, format = 'g', digits = 6)))
}

# Rescales site mortality parameters fitted with PET in cm to PET in mm: the PET term
# B2 x PET is unchanged when B2 is divided by 10.  TimeZeroPET is multiplied by 10.
convert_pet_cm_to_mm <- function(B2_cm, TimeZeroPET_cm = NA) {
  c(SiteMortalityB2 = B2_cm / 10, TimeZeroPET = TimeZeroPET_cm * 10)
}
```

### Field data

Field data for three species across 100 sites: age, DBH (cm), whether the tree died,
and an empirical bark thickness coefficient (`BT_coeff`, cm of bark per cm of DBH), from
[the fire and tree mortality database](https://www.nrs.fs.fed.us/pubs/60342).
Bark thickness is the coefficient times DBH, as in the extension.


``` r
FD_write <- read.csv('Practice_Data/PracticeData.csv')
head(FD_write)
```

```
##   X SiteNumbers Species Age BT_coeff       DBH Dead
## 1 1           1       3  49    0.052 31.692879    1
## 2 2           1       3 227    0.052 82.760891    0
## 3 3           1       3  36    0.052 24.433720    0
## 4 4           1       1  10    0.028  6.295774    1
## 5 5           1       2  89    0.049 60.262363    0
## 6 6           1       3 218    0.052 69.933239    0
```

``` r
FD_write$Bark <- FD_write$BT_coeff * FD_write$DBH
```

### Raster data

Example rasters for the sites: the previous year's climatic water deficit, the effective
wind speed on the day of the fire, fuels, and post-fire RdNBR. Here every site is one
pixel; real data will need matching to their coverage. The example has no clay, PET,
ladder fuel, FWI or coarse fuel layers, so those terms are left out below.


``` r
Rasters <- rast(list.files('Practice_Data', pattern = '\\.tif$', full.names = TRUE))
plot(Rasters)
```

![plot of chunk unnamed-chunk-4](Calculating_Mortality_files/figure-gfm/unnamed-chunk-4-1.png)

``` r
R_df <- as.data.frame(Rasters)
TestingSet <- merge(FD_write, R_df, by = 'SiteNumbers', all.x = TRUE)
```

### Fitting cohort mortality

A logistic model of whether a tree died against bark thickness and site mortality gives
CohortMortalityB0 (intercept), B1 (bark) and B2 (site mortality).


``` r
glm1 <- glm(Dead ~ Bark + RDNBR, family = binomial, data = TestingSet)
summary(glm1)
```

```
## 
## Call:
## glm(formula = Dead ~ Bark + RDNBR, family = binomial, data = TestingSet)
## 
## Coefficients:
##               Estimate Std. Error z value Pr(>|z|)    
## (Intercept) -0.6403643  0.1756475  -3.646 0.000267 ***
## Bark        -0.7944687  0.0534689 -14.859  < 2e-16 ***
## RDNBR        0.0043865  0.0003283  13.359  < 2e-16 ***
## ---
## Signif. codes:  0 '***' 0.001 '**' 0.01 '*' 0.05 '.' 0.1 ' ' 1
## 
## (Dispersion parameter for binomial family taken to be 1)
## 
##     Null deviance: 2692.9  on 1999  degrees of freedom
## Residual deviance: 2230.7  on 1997  degrees of freedom
## AIC: 2236.7
## 
## Number of Fisher Scoring iterations: 4
```


``` r
BarkThickness <- seq(0, 10, .1)
pred <- function(rdnbr) predict(glm1, data.frame(Bark = BarkThickness, RDNBR = rdnbr), type = 'response', se = TRUE)
lines_se <- function(p, col) {
  lines(BarkThickness, p$fit, col = col, lwd = 3)
  lines(BarkThickness, p$fit + p$se.fit, col = col, lty = 3)
  lines(BarkThickness, p$fit - p$se.fit, col = col, lty = 3)
}
plot(FD_write$Bark, FD_write$Dead, pch = 16, xlab = 'Bark thickness (cm)', ylab = '(p) Mortality',
     ylim = c(0, 1), xlim = c(0, 10))
lines_se(pred(200), 'blue'); lines_se(pred(548), 'orange'); lines_se(pred(1200), 'red')
legend('topright', legend = c('High RdNBR (1200)', 'Mean RdNBR (548)', 'Low RdNBR (200)'),
       lty = 1, col = c('red', 'orange', 'blue'))
```

![plot of chunk unnamed-chunk-6](Calculating_Mortality_files/figure-gfm/unnamed-chunk-6-1.png)

### Species bark parameters

With Density Succession, cohorts carry their DBH, and the extension uses
bark thickness = `BarkThicknessCoefficient` x DBH, capped at `MaximumBarkThickness`, when
the species table has a `BarkThicknessCoefficient` column. Without that column (or for
cohorts without a DBH) it falls back to the age curve
MaximumBarkThickness x Age / (Age + AgeDBH). Both are fitted here, so the species table
works either way.


``` r
FitDBHfunction <- function(Age, par, Obs) {
  DBH_out <- (par[1] * Age) / (Age + par[2])
  -sum(dnorm(DBH_out, mean = Obs, sd = 3, log = TRUE))
}

DF <- NULL
for (i in unique(FD_write$Species)) {
  OneSp <- FD_write[FD_write$Species == i, ]
  opt1 <- optim(c(60, 400), FitDBHfunction, Age = OneSp$Age, Obs = OneSp$DBH)
  maxDBH <- opt1$par[1]; AgeDBH <- opt1$par[2]
  DBH_out <- (maxDBH * OneSp$Age) / (OneSp$Age + AgeDBH)
  plot(OneSp$Age, DBH_out, main = paste0('Species ', i), xlab = 'Age', ylab = 'DBH (cm)')
  points(OneSp$Age, OneSp$DBH, col = 'red')
  DF <- rbind(DF, data.frame(Species = i,
                             AgeDBH = AgeDBH,
                             MaximumBarkThickness = maxDBH * OneSp$BT_coeff[1],
                             BarkThicknessCoefficient = OneSp$BT_coeff[1],
                             score = summary(lm(DBH_out ~ OneSp$DBH))$r.squared))
}
```

![plot of chunk unnamed-chunk-7](Calculating_Mortality_files/figure-gfm/unnamed-chunk-7-1.png)

![plot of chunk unnamed-chunk-7](Calculating_Mortality_files/figure-gfm/unnamed-chunk-7-2.png)

![plot of chunk unnamed-chunk-7](Calculating_Mortality_files/figure-gfm/unnamed-chunk-7-3.png)

``` r
print(DF)
```

```
##   Species    AgeDBH MaximumBarkThickness BarkThicknessCoefficient     score
## 1       3  99.12625             5.609775                    0.052 0.8788746
## 2       1 107.44713             2.326237                    0.028 0.7815938
## 3       2  94.64904             4.553223                    0.049 0.8346437
```

Note: the 2021 version reported the half-saturation age (`AgeDBH`) in a column called
`maxDBH`; the columns above are named as in the species table.

### Fitting site mortality

Site mortality (here RdNBR) against the site predictors, with the extension's default
inverse link and a Gamma error distribution. The example's `Fuels` layer is used as fine
fuels with a `MaximumFineFuels` of 1000 g m-2.


``` r
TestingSet$FineFuels <- TestingSet$Fuels
TestingSet <- fuel_fractions(TestingSet, MaximumFineFuels = 1000)
glm2 <- fit_site_mortality(TestingSet, link = 'inverse')
summary(glm2)
```

```
## 
## Call:
## glm(formula = f, family = family, data = d)
## 
## Coefficients:
##                          Estimate Std. Error t value Pr(>|t|)    
## (Intercept)             3.178e-03  1.930e-05  164.63  < 2e-16 ***
## Eff_Windspeed          -3.542e-05  3.570e-07  -99.19  < 2e-16 ***
## Climatic_Water_Deficit -1.765e-07  4.863e-08   -3.63 0.000291 ***
## FineFuelFraction       -1.744e-03  3.577e-05  -48.74  < 2e-16 ***
## ---
## Signif. codes:  0 '***' 0.001 '**' 0.01 '*' 0.05 '.' 0.1 ' ' 1
## 
## (Dispersion parameter for Gamma family taken to be 0.02216914)
## 
##     Null deviance: 245.618  on 1999  degrees of freedom
## Residual deviance:  47.326  on 1996  degrees of freedom
## AIC: 23187
## 
## Number of Fisher Scoring iterations: 4
```

Other links can be compared; with real data, compare by AIC and by how well the fitted
dNBR distribution matches observed fires.


``` r
glm3 <- fit_site_mortality(TestingSet, link = 'log')
glm4 <- fit_site_mortality(TestingSet, link = 'identity')
sapply(list(inverse = glm2, log = glm3, identity = glm4), AIC)
```

```
##  inverse      log identity 
## 23186.78 21830.13 21260.66
```


``` r
ord <- order(TestingSet$Eff_Windspeed)
nd <- function(ff) data.frame(Eff_Windspeed = TestingSet$Eff_Windspeed[ord],
                              Climatic_Water_Deficit = median(TestingSet$Climatic_Water_Deficit),
                              FineFuelFraction = ff)
plot(TestingSet$Eff_Windspeed, TestingSet$RDNBR, pch = 16, xlab = 'Effective wind speed', ylab = 'RdNBR')
for (x in list(list(0, 'blue'), list(median(TestingSet$FineFuelFraction), 'orange'),
               list(quantile(TestingSet$FineFuelFraction, .95), 'red'))) {
  p <- predict(glm2, nd(x[[1]]), type = 'response', se = TRUE)
  lines(TestingSet$Eff_Windspeed[ord], p$fit, col = x[[2]], lwd = 3)
}
```

```
## Warning in data.frame(Eff_Windspeed = TestingSet$Eff_Windspeed[ord],
## Climatic_Water_Deficit = median(TestingSet$Climatic_Water_Deficit), : row names
## were found from a short variable and have been discarded
```

``` r
legend('topleft', legend = c('High fuels', 'Median fuels', 'No fuels'), lty = 1, col = c('red', 'orange', 'blue'))
```

![plot of chunk unnamed-chunk-10](Calculating_Mortality_files/figure-gfm/unnamed-chunk-10-1.png)

### Parameters for the input file


``` r
cat(site_mortality_parameters(glm2), sep = '\n')
```

```
## SiteMortalityLink inverse
## SiteMortalityB0  0.003178
## SiteMortalityB1        0
## SiteMortalityB2        0
## SiteMortalityB3  -3.54165e-05
## SiteMortalityB4  -1.76507e-07
## SiteMortalityB5  -0.00174355
## SiteMortalityB6        0
## SiteMortalityB7        0
## SiteMortalityB8        0
```

``` r
cat(sprintf('CohortMortalityB0 %s\nCohortMortalityB1 %s\nCohortMortalityB2 %s\n',
            signif(coef(glm1)[1], 6), signif(coef(glm1)[2], 6), signif(coef(glm1)[3], 6)))
```

```
## CohortMortalityB0 -0.640364
## CohortMortalityB1 -0.794469
## CohortMortalityB2 0.0043865
```

Species table columns (`SpeciesCode` must be the LANDIS species code):


``` r
print(DF[, c('Species', 'AgeDBH', 'MaximumBarkThickness', 'BarkThicknessCoefficient')])
```

```
##   Species    AgeDBH MaximumBarkThickness BarkThicknessCoefficient
## 1       3  99.12625             5.609775                    0.052
## 2       1 107.44713             2.326237                    0.028
## 3       2  94.64904             4.553223                    0.049
```

### Parameters fitted with PET in cm

Site mortality parameters fitted for the v7 SCRAPPLE-DS, where PET was in cm, keep the
same fire behavior with PET in mm when B2 is divided by 10 (and TimeZeroPET multiplied
by 10). For example, the Sierra (TCSI) calibration's SiteMortalityB2 of -0.000010 becomes:


``` r
convert_pet_cm_to_mm(B2_cm = -0.000010)
```

```
## SiteMortalityB2     TimeZeroPET 
##          -1e-06              NA
```
