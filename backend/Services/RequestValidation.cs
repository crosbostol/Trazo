using System.Text.Json;
using Progress.Api.DTOs;
using Progress.Api.Models;

namespace Progress.Api.Services;

public static class RequestValidation
{
    public static List<ImportIssue> Validate(CreateActivityRequest r)
    {
        var issues = new List<ImportIssue>();
        void Check(bool valid, string field, string message, string code = "invalid_value", params string[] related)
        {
            if (!valid && issues.Count < ImportIssue.Limit)
                issues.Add(new(field, code, message, RelatedPaths: related.Length == 0 ? null : related));
        }

        Check(r.Date != default, "date", "Usa una fecha válida con formato AAAA-MM-DD.");
        Check(Enum.IsDefined(r.Type), "type", "Tipo no válido.");
        Check(r.ActivitySubtype is null || (r.Type == ActivityType.Other && !string.IsNullOrWhiteSpace(r.ActivitySubtype) && r.ActivitySubtype.Length <= 200 && !r.ActivitySubtype.Contains('\0')),
            "activitySubtype", "El subtipo es opcional y solo corresponde a Other: usa texto de hasta 200 caracteres, sin caracteres nulos ni solo espacios.");
        Check(r.DurationSeconds > 0, "durationSeconds", "La duración debe ser un entero positivo en segundos.");
        Check(r.Mood is null or >= 1 and <= 5, "mood", "Usa una escala de 1 a 5.");
        Check(r.Energy is null or >= 1 and <= 5, "energy", "Usa una escala de 1 a 5.");
        Check(r.Rpe is null or >= 1 and <= 10, "rpe", "Usa una escala de 1 a 10.");
        void Notes(string? value, string field)
        {
            Check(value?.Length is not > 10000, field, "Máximo 10000 caracteres.", "too_long");
            Check(value?.Contains('\0') != true, field, "El texto no puede contener el carácter nulo.");
        }
        Notes(r.Notes, "notes");
        Notes(r.SubjectiveNotes, "subjectiveNotes");

        Check(r.Type == ActivityType.Running || r.Running is null, "running", "Estos detalles requieren una actividad Running.");
        Check(r.Type != ActivityType.Running || r.Running is not null, "running", "Una actividad Running requiere sus detalles; las métricas pueden ser null.");
        Check(r.Type == ActivityType.Walking || r.Walking is null, "walking", "Estos detalles requieren una actividad Walking.");
        Check(r.Type != ActivityType.Walking || r.Walking is not null, "walking", "Una actividad Walking requiere walking; puede ser {}.");
        Check(r.Type == ActivityType.Strength || r.Exercises is null or { Count: 0 }, "exercises", "Los ejercicios requieren una actividad Strength.");
        Check(r.Type != ActivityType.Strength || r.Exercises is { Count: > 0 }, "exercises", "Una actividad Strength requiere al menos un ejercicio.");

        void Details(object details, string prefix)
        {
            foreach (var p in details.GetType().GetProperties())
            {
                var value = p.GetValue(details);
                var field = prefix + JsonNamingPolicy.CamelCase.ConvertName(p.Name);
                if (value is double d)
                {
                    if (!double.IsFinite(d)) Check(false, field, "Usa un número finito.", "not_finite");
                    else if (p.Name.EndsWith("PaceSecondsPerKm"))
                        Check(d > 0, field, "El ritmo debe ser positivo en segundos por km o null.");
                    else if (p.Name.EndsWith("TrainingEffect"))
                        Check(d is >= 0 and <= 5, field, "El efecto de entrenamiento usa una escala de 0 a 5.");
                    else if (p.Name is not ("MinElevationMeters" or "MaxElevationMeters"))
                        Check(d >= 0, field, "La métrica debe ser no negativa.");
                }
                if (value is int i)
                {
                    if (p.Name.EndsWith("HeartRate"))
                        Check(i > 0, field, "La frecuencia cardíaca debe ser positiva o null.");
                    else Check(i >= 0, field, "La métrica debe ser no negativa.");
                }
            }
        }
        void Compare(double? lower, double? upper, string field, string other, string message)
        {
            Check(!(lower > upper), field, message, "exceeds_limit", other);
        }
        if (r.Walking is { } walking)
        {
            Details(walking, "walking.");
            Compare(walking.AverageHeartRate, walking.MaxHeartRate, "walking.averageHeartRate", "walking.maxHeartRate", "La FC media no puede superar la máxima.");
            Compare(walking.AverageCadence, walking.MaxCadence, "walking.averageCadence", "walking.maxCadence", "La cadencia media no puede superar la máxima.");
            Compare(walking.MinElevationMeters, walking.MaxElevationMeters, "walking.minElevationMeters", "walking.maxElevationMeters", "La altitud mínima no puede superar la máxima.");
            Compare(walking.ActiveCalories, walking.TotalCalories, "walking.activeCalories", "walking.totalCalories", "Las calorías activas no pueden superar las totales.");
            Check(walking.TotalDurationSeconds is null || walking.TotalDurationSeconds == r.DurationSeconds,
                "walking.totalDurationSeconds", "Debe coincidir con la duración de la actividad.", "duration_mismatch", "durationSeconds");
            Compare(walking.MovingDurationSeconds, r.DurationSeconds, "walking.movingDurationSeconds", "durationSeconds", "No puede superar la duración total.");
        }
        if (r.Running is { } running)
        {
            Details(running, "running.");
            Compare(running.AverageHeartRate, running.MaxHeartRate, "running.averageHeartRate", "running.maxHeartRate", "La FC media no puede superar la máxima.");
            Compare(running.AverageCadence, running.MaxCadence, "running.averageCadence", "running.maxCadence", "La cadencia media no puede superar la máxima.");
            Compare(running.MinElevationMeters, running.MaxElevationMeters, "running.minElevationMeters", "running.maxElevationMeters", "La altitud mínima no puede superar la máxima.");
            Compare(running.ActiveCalories, running.TotalCalories, "running.activeCalories", "running.totalCalories", "Las calorías activas no pueden superar las totales.");
            Compare(running.AveragePowerWatts, running.MaxPowerWatts, "running.averagePowerWatts", "running.maxPowerWatts", "La potencia media no puede superar la máxima.");
            Check(running.TotalDurationSeconds is null || running.TotalDurationSeconds == r.DurationSeconds,
                "running.totalDurationSeconds", "Debe coincidir con la duración de la actividad.", "duration_mismatch", "durationSeconds");
            Compare(running.MovingDurationSeconds, r.DurationSeconds, "running.movingDurationSeconds", "durationSeconds", "No puede superar la duración total.");
            Check((long)(running.RunningDurationSeconds ?? 0) + (running.WalkingDurationSeconds ?? 0) <= r.DurationSeconds,
                running.RunningDurationSeconds.HasValue ? "running.runningDurationSeconds" : "running.walkingDurationSeconds",
                "Los tiempos corriendo y caminando no pueden superar el total de la actividad.", "running_duration_exceeds_total",
                "durationSeconds", running.RunningDurationSeconds.HasValue ? "running.walkingDurationSeconds" : "running.runningDurationSeconds");

            var laps = running.Laps ?? [];
            Check(running.Laps != null, "running.laps", "Usa una lista de vueltas u omite el campo.", "array_required");
            var numbers = new HashSet<int>();
            for (int index = 0; index < laps.Count && issues.Count < ImportIssue.Limit; index++)
            {
                var path = $"running.laps[{index}]";
                var lap = laps[index];
                if (lap is null) { Check(false, path, "Se esperaba una vuelta.", "object_required"); continue; }
                Check(lap.LapNumber > 0, path + ".lapNumber", "Indica un número de vuelta positivo.");
                Check(numbers.Add(lap.LapNumber), path + ".lapNumber", "No repitas el número de vuelta.", "duplicate");
                Check(lap.DistanceKm is not double km || double.IsFinite(km) && km > 0, path + ".distanceKm", "Indica una distancia positiva y finita.");
                Check(lap.DurationSeconds is null or > 0, path + ".durationSeconds", "Usa segundos enteros positivos.");
                Check(lap.AveragePaceSecondsPerKm is not double pace || double.IsFinite(pace) && pace > 0,
                    path + ".averagePaceSecondsPerKm", "Usa un ritmo positivo y finito.");
                Check(lap.DistanceKm != null || lap.DurationSeconds != null, path + ".durationSeconds",
                    "Cada vuelta requiere distancia o duración positiva.", "missing_measurement", path + ".distanceKm");
            }
            // Half a rounding unit per lap and one for the total. Laps can be partial.
            Check(laps.Sum(x => (long)(x?.DurationSeconds ?? 0)) <= (long)r.DurationSeconds + (laps.Count + 1L) / 2,
                "running.laps", "La suma de tiempos de vueltas supera la duración total incluso con redondeo.", "lap_duration_sum", "durationSeconds");
            if (running.DistanceKm is { } distance)
                Check(laps.Sum(x => x?.DistanceKm ?? 0) <= distance + .005 * (laps.Count(x => x?.DistanceKm != null) + 1),
                    "running.laps", "La suma de distancias supera el total incluso con redondeo.", "lap_distance_sum", "running.distanceKm");
        }

        var orders = new HashSet<int>();
        var exercises = r.Exercises ?? [];
        for (int i = 0; i < exercises.Count && issues.Count < ImportIssue.Limit; i++)
        {
            var path = $"exercises[{i}]";
            var exercise = exercises[i];
            if (exercise is null) { Check(false, path, "Se esperaba un ejercicio.", "object_required"); continue; }
            var name = exercise.ExerciseName;
            Check(!string.IsNullOrWhiteSpace(name) && !name.Contains('\0') && name.Length <= 200,
                path + ".exerciseName", "Indica un nombre de hasta 200 caracteres sin caracteres nulos.");
            Check(exercise.Order >= 0, path + ".order", "Usa un orden no negativo.");
            Check(orders.Add(exercise.Order), path + ".order", "El orden no debe repetirse.", "duplicate");
            Check(exercise.Sets is { Count: > 0 }, path + ".sets", "Añade al menos un set.", "required");
            var numbers = new HashSet<int>();
            if (exercise.Sets == null) continue;
            for (int j = 0; j < exercise.Sets.Count && issues.Count < ImportIssue.Limit; j++)
            {
                var item = $"{path}.sets[{j}]";
                var set = exercise.Sets[j];
                if (set is null) { Check(false, item, "Se esperaba un set.", "object_required"); continue; }
                Check(set.SetNumber > 0, item + ".setNumber", "Usa un número de set positivo.");
                Check(numbers.Add(set.SetNumber), item + ".setNumber", "No repitas el número de set en el ejercicio.", "duplicate");
                Check(set.Reps >= 0 && (set.Reps > 0 || set.DurationSeconds > 0), item + ".reps",
                    "Indica repeticiones positivas o cero con duración positiva.", "invalid_reps", item + ".durationSeconds");
                Check(set.WeightKg is not double kg || double.IsFinite(kg) && kg >= 0, item + ".weightKg", "Usa un peso finito no negativo o null.");
                Check(set.DurationSeconds is null or > 0, item + ".durationSeconds", "Usa segundos enteros positivos o null.");
                Compare(set.DurationSeconds, r.DurationSeconds, item + ".durationSeconds", "durationSeconds", "El set no puede durar más que la actividad.");
                Check(set.Side is null || Enum.IsDefined(set.Side.Value), item + ".side", "Usa Left, Right, Both o null.", "invalid_enum");
            }
        }
        return issues;
    }

    public static Dictionary<string, string[]> Validate(CreateBodyRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        if (r.Date == default) errors["date"] = ["Indica una fecha válida."];
        if (!double.IsFinite(r.WeightKg) || r.WeightKg <= 0) errors["weightKg"] = ["El peso debe ser positivo."];
        if (r.BodyFatPercentage is { } fat && (!double.IsFinite(fat) || fat < 0 || fat > 100)) errors["bodyFatPercentage"] = ["Usa un porcentaje finito entre 0 y 100."];
        if (r.Notes?.Length > 10000) errors["notes"] = ["Máximo 10000 caracteres."];
        if (r.Notes?.Contains('\0') == true) errors["notes"] = ["El texto no puede contener el carácter nulo."];
        return errors;
    }
}
