import type { FitMessages, TimeInZoneMesg } from "@garmin/fitsdk";

const scale = (value: number | undefined, by = 1) =>
  Number.isFinite(value) ? Math.round(value! * by) : null;
const positive = (value: number | undefined) =>
  value != null && Number.isFinite(value) && value > 0 ? value : null;
const cadence = (cycles: number | undefined, fraction = 0) =>
  cycles == null ? null : scale(cycles + fraction, 2);
const ms = (v: number) => Math.round(v * 1000);
const timestamp = (t: unknown) => (t instanceof Date ? t.getTime() : NaN);

function zones(bounds: number[] = [], times: number[] = []) {
  // Slot zero measures time below zone one. The final boundary is a cap.
  const valid = bounds.filter((x) => x != null && x > 0);
  const count = Math.min(valid.length - 1, times.length - 1);
  if (
    count < 1 ||
    !Array.from(times.slice(0, count + 1)).every(Number.isFinite)
  )
    return null;
  return {
    lowerBounds: valid.slice(0, count),
    timeMs: times.slice(1, count + 1).map(ms),
    belowMs: ms(times[0]),
  };
}

function normalize(m: FitMessages, hash: string) {
  const sessions = m.sessionMesgs ?? [];
  if (sessions.length !== 1 || String(sessions[0].sport) !== "running")
    throw Error(
      "Elige un FIT de una sola carrera. Para otros deportes puedes importar JSON.",
    );
  const s = sessions[0],
    records = m.recordMesgs ?? [];
  const start = timestamp(s.startTime);
  if (
    !Number.isFinite(start) ||
    s.totalTimerTime == null ||
    s.totalTimerTime <= 0 ||
    !records.length
  )
    throw Error(
      "Faltan la hora de inicio, el cronómetro o las muestras de la carrera.",
    );
  const relative = (t: unknown) => Math.round((timestamp(t) - start) / 1000);
  const seconds = records.map((r) => relative(r.timestamp));
  if (
    seconds.some(
      (t, i) => !Number.isFinite(t) || t < 0 || (i > 0 && t <= seconds[i - 1]),
    )
  )
    throw Error("La secuencia de muestras no es válida.");
  const elapsedSeconds = Math.max(
    seconds.at(-1)!,
    Math.ceil(s.totalElapsedTime ?? s.totalTimerTime),
  );
  if (elapsedSeconds > 86400 || records.length > 86401)
    throw Error("La carrera supera el límite de 24 horas.");
  const timerMs = ms(s.totalTimerTime);
  const pauseEdges: number[] = [];
  let stop: number | undefined;
  for (const e of m.eventMesgs ?? []) {
    if (String(e.event) !== "timer") continue;
    const t = relative(e.timestamp);
    if (String(e.eventType).startsWith("stop")) stop = t;
    if (String(e.eventType) === "start" && stop != null && t > stop) {
      pauseEdges.push(stop, t);
      stop = undefined;
    }
  }
  const segments = (m.splitMesgs ?? [])
    .flatMap((x) => {
      const kind = (
        { rwdRun: "run", rwdStand: "stand", rwdWalk: "walk" } as Record<
          string,
          string
        >
      )[String(x.splitType)];
      if (
        !kind ||
        x.startTime == null ||
        x.endTime == null ||
        x.totalTimerTime == null
      )
        return [];
      // Some Garmin splits have valid edges but an impossible timer (e.g. 9 s in a 2 s window).
      const start = relative(x.startTime),
        end = relative(x.endTime);
      return [
        {
          kind,
          start,
          end,
          timerMs:
            x.totalTimerTime > end - start + 2 ? null : ms(x.totalTimerTime),
        },
      ];
    })
    .sort((a, b) => a.start - b.start);
  const segmentTime = (kind: string) => {
    const total = m.splitSummaryMesgs?.find(
      (x) => String(x.splitType) === kind,
    )?.totalTimerTime;
    return scale(total);
  };
  const laps = (m.lapMesgs ?? []).flatMap((x) => {
    if (x.startTime == null || x.totalTimerTime == null) return [];
    const start = relative(x.startTime),
      step = typeof x.wktStepIndex === "number" ? x.wktStepIndex : null;
    const label = String(
      x.intensity ??
        (step == null ? null : m.workoutStepMesgs?.[step]?.intensity),
    );
    return [
      {
        start,
        end: Math.min(
          elapsedSeconds,
          start + Math.round(x.totalElapsedTime ?? x.totalTimerTime),
        ),
        timerMs: ms(x.totalTimerTime),
        distanceCm: scale(x.totalDistance, 100),
        avgBpm: positive(x.avgHeartRate),
        maxBpm: positive(x.maxHeartRate),
        avgWatts: scale(x.avgPower),
        step,
        intensity: [
          "active",
          "rest",
          "warmup",
          "cooldown",
          "recovery",
          "interval",
        ].includes(label)
          ? label
          : null,
      },
    ];
  });
  const z: TimeInZoneMesg =
    m.timeInZoneMesgs?.find((x) => String(x.referenceMesg) === "session") ?? {};
  const series = {
    version: 1,
    timerMs,
    elapsedSeconds,
    seconds,
    distanceCm: records.map((r) => scale(r.distance, 100)),
    speedMmS: records.map((r) => scale(r.enhancedSpeed ?? r.speed, 1000)),
    altitudeDm: records.map((r) => scale(r.enhancedAltitude ?? r.altitude, 10)),
    bpm: records.map((r) => positive(r.heartRate)),
    cadence128: records.map((r) =>
      r.cadence == null
        ? null
        : scale(r.cadence + (r.fractionalCadence ?? 0), 256),
    ),
    watts: records.map((r) => scale(r.power)),
    field90: records.map((r) => scale((r as { 90?: number })[90])),
    segments,
    laps,
    pauseEdges,
    heartZones: zones(z.hrZoneHighBoundary, z.timeInHrZone),
    powerZones: zones(z.powerZoneHighBoundary, z.timeInPowerZone),
  };
  const duration = Math.round(timerMs / 1000);
  const meters = s.totalDistance ?? 0;
  const summary = {
    totalDurationSeconds: duration,
    distanceKm: meters > 0 ? meters / 1000 : null,
    movingDurationSeconds: scale(s.totalMovingTime),
    runningDurationSeconds: segmentTime("rwdRun"),
    walkingDurationSeconds: segmentTime("rwdWalk"),
    averagePaceSecondsPerKm: meters > 0 ? timerMs / meters : null,
    bestPaceSecondsPerKm: positive(
      1000 / (s.enhancedMaxSpeed ?? s.maxSpeed ?? 0),
    ),
    averageHeartRate: positive(s.avgHeartRate),
    maxHeartRate: positive(s.maxHeartRate),
    averagePowerWatts: s.avgPower ?? null,
    maxPowerWatts: s.maxPower ?? null,
    averageCadence: cadence(
      s.avgRunningCadence ?? s.avgCadence,
      s.avgFractionalCadence,
    ),
    maxCadence: cadence(
      s.maxRunningCadence ?? s.maxCadence,
      s.maxFractionalCadence,
    ),
    minElevationMeters: s.enhancedMinAltitude ?? s.minAltitude ?? null,
    maxElevationMeters: s.enhancedMaxAltitude ?? s.maxAltitude ?? null,
    totalAscentMeters: s.totalAscent ?? null,
    totalDescentMeters: s.totalDescent ?? null,
    totalCalories: s.totalCalories ?? null,
    aerobicTrainingEffect: s.totalTrainingEffect ?? null,
    anaerobicTrainingEffect: s.totalAnaerobicTrainingEffect ?? null,
    trainingLoad: scale(s.trainingLoadPeak),
    laps: laps.flatMap((lap, i) => {
      const distanceKm = positive((lap.distanceCm ?? 0) / 100000),
        durationSeconds = positive(Math.round(lap.timerMs / 1000));
      return durationSeconds || distanceKm
        ? [
            {
              lapNumber: i + 1,
              distanceKm,
              durationSeconds,
              averagePaceSecondsPerKm:
                distanceKm && durationSeconds
                  ? lap.timerMs / 1000 / distanceKm
                  : null,
            },
          ]
        : [];
    }),
  };
  const event = m.activityMesgs?.[0];
  // The SDK may expose local_date_time as seconds from the FIT epoch.
  const local =
    typeof event?.localTimestamp === "number"
      ? Date.UTC(1989, 11, 31) + event.localTimestamp * 1000
      : timestamp(event?.localTimestamp);
  const offset = local - timestamp(event?.timestamp);
  const date =
    Number.isFinite(offset) && Math.abs(offset) <= 14 * 3600000
      ? new Date(start + offset).toISOString().slice(0, 10)
      : new Intl.DateTimeFormat("sv-SE", {
          timeZone: "America/Santiago",
        }).format(start);
  return { date, hash, sport: "running", summary, series };
}

export async function decodeFit(bytes: ArrayBuffer) {
  if (!bytes.byteLength || bytes.byteLength > 8 * 1024 * 1024)
    throw Error("El FIT debe pesar entre 1 byte y 8 MB.");
  const { Decoder, Stream } = await import("@garmin/fitsdk");
  let messages: FitMessages;
  try {
    const decoder = new Decoder(Stream.fromArrayBuffer(bytes));
    if (!decoder.checkIntegrity()) throw Error();
    const result = decoder.read({ includeUnknownData: true });
    if (result.errors.length) throw Error();
    messages = result.messages;
  } catch {
    throw Error(
      "No se pudo verificar el FIT. Descárgalo otra vez y selecciona el archivo sin comprimir.",
    );
  }
  const hash = Array.from(
    new Uint8Array(await crypto.subtle.digest("SHA-256", bytes)),
    (x) => x.toString(16).padStart(2, "0"),
  ).join("");
  return normalize(messages, hash);
}
export type RunFit = Awaited<ReturnType<typeof decodeFit>>;
