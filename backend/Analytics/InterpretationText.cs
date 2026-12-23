namespace Progress.Api.Analytics;

internal static class InterpretationText
{
    public static string For(Insight insight)
    {
        if (insight.Status == Finding.Insufficient)
        {
            if (insight.Blocker != null) return insight.Blocker;
            var missing = insight.Samples.First(s => s.Missing > 0);
            return $"Hay {missing.Valid} de {missing.Minimum} observaciones necesarias ({missing.Unit}).";
        }
        if (insight.Status == Finding.Unclear)
            return "La comparación no muestra una dirección clara y estable.";
        var lower = insight.Difference < 0;
        var falling = insight.Value < 0;
        return insight.Code switch
        {
            "load.rpe" or "load.garmin" => lower
                ? "La carga registrada es inferior a la referencia de los bloques previos."
                : "La carga registrada supera la referencia de los bloques previos.",
            "gap.all" or "gap.running" => "Se observaron varios períodos sin registro con datos de carga previa.",
            "gap.return" => lower ? "A FC similar, el ritmo fue más rápido al volver a correr."
                : "A FC similar, el ritmo fue más lento al volver a correr.",
            "run.pace" => lower ? "El ritmo fue más rápido con FC similar." : "El ritmo fue más lento con FC similar.",
            "run.heartRate" => lower ? "La FC fue menor a ritmo similar." : "La FC fue mayor a ritmo similar.",
            "run.longest" => "Esta fue la mayor distancia registrada en el período.",
            "volume.duration" => "La mediana describe la duración habitual de las sesiones registradas.",
            "relation.strength" => lower ? "El ritmo fue más rápido en las carreras con fuerza previa registrada."
                : "El ritmo fue más lento en las carreras con fuerza previa registrada.",
            _ when insight.Topic == "pattern" => falling
                ? "Las variables tendieron a moverse en direcciones opuestas."
                : "Las variables tendieron a moverse en la misma dirección.",
            _ when insight.WeeklyValues.Length > 0 => falling
                ? "La tendencia semanal fue descendente." : "La tendencia semanal fue ascendente.",
            _ => lower ? "Se observaron valores menores en el período reciente."
                : "Se observaron valores mayores en el período reciente."
        };
    }
}
