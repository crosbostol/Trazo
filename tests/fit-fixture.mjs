import { Encoder } from "../frontend/node_modules/@garmin/fitsdk/src/index.js";

// Entirely synthetic. Include fields that must never make it to the network.
export function sample(sport = "running") {
  const writer = new Encoder();
  const start = new Date("2025-03-03T15:20:00Z");
  const at = (t) => new Date(+start + t * 1000);
  writer.writeMesg({
    mesgNum: 0,
    type: "activity",
    timeCreated: start,
    serialNumber: 1234567,
  });
  for (let t = 0; t <= 125; t++) {
    if (t > 60 && t < 65) continue;
    writer.writeMesg({
      mesgNum: 20,
      timestamp: at(t),
      distance: 2 * Math.min(t, t <= 60 ? t : t - 5),
      heartRate: t === 6 ? undefined : 126,
      positionLat: 123456789,
      positionLong: 987654321,
      enhancedSpeed: 2,
      enhancedAltitude: 125,
      power: 200,
      cadence: 79,
      fractionalCadence: 0.5,
    });
  }
  for (const [t, eventType] of [
    [0, "start"],
    [60, "stopAll"],
    [65, "start"],
    [125, "stopAll"],
  ])
    writer.writeMesg({
      mesgNum: 21,
      event: "timer",
      eventType,
      timestamp: at(t),
    });
  writer.writeMesg({
    mesgNum: 312,
    splitType: "rwdWalk",
    startTime: at(8),
    endTime: at(9),
    totalTimerTime: 9,
  });
  writer.writeMesg({
    mesgNum: 216,
    referenceMesg: "session",
    hrZoneHighBoundary: [100, 120, 140, 160, 180, 200],
    timeInHrZone: [10, 20, 90, 0, 0, 0, 0],
  });
  writer.writeMesg({
    mesgNum: 19,
    timestamp: at(125),
    startTime: start,
    totalTimerTime: 120,
    totalElapsedTime: 125,
    totalDistance: 240,
  });
  writer.writeMesg({
    mesgNum: 18,
    timestamp: at(125),
    sport,
    startTime: start,
    totalTimerTime: 120,
    totalElapsedTime: 125,
    totalDistance: 240,
    avgHeartRate: 126,
    maxHeartRate: 140,
    totalCalories: 32,
  });
  return writer.close();
}
