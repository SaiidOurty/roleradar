namespace RoleRadar.Core;

/// <summary>Where a pay figure comes from (<see cref="SalaryFigure"/>).</summary>
public enum PayBasis
{
    /// <summary>The adverts state the figure and what it's per.</summary>
    Advertised,

    /// <summary>The adverts state the figure but not what it's per; the period is read from its size (<see cref="Pay.Of"/>).</summary>
    Inferred,

    /// <summary>No advert states pay; the figure is the middle half of similar roles that do (annual only).</summary>
    Estimated,
}
