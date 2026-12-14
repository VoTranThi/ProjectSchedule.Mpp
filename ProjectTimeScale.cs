namespace ProjectSchedule.Mpp;

// Project-level time conversion settings, read from Props once and shared by Values and MppCalendars.
internal sealed record ProjectTimeScale(double MinutesPerDay, double MinutesPerWeek, double DaysPerMonth)
{
    internal static ProjectTimeScale FromProps(Props props) => new(
        props.Number(ProjectProp.MinutesPerDay, DurationUnits.DefaultMinutesPerDay),
        props.Number(ProjectProp.MinutesPerWeek, DurationUnits.DefaultMinutesPerWeek),
        props.Number(ProjectProp.DaysPerMonth, DurationUnits.DefaultDaysPerMonth));

    internal double Minutes(int unit, double fallback = 1) =>
        DurationUnits.Minutes(unit, MinutesPerDay, MinutesPerWeek, DaysPerMonth, fallback);
}
