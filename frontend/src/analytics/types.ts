import type { ActivityType } from "../types";

type Maybe = number | null;
export type Range = { from: string; to: string; days: number };
export type Period = {
  asOf: string;
  selected: Range;
  previous: Range | null;
  recent: Range | null;
};
export type Volume = {
  sessions: number;
  activeDays: number;
  minutes: number;
  km: Maybe;
  perceivedLoad: Maybe;
  withRpe: number;
  garminLoad: Maybe;
  withGarmin: number;
};
export type Week = {
  range: Range;
  totals: Volume;
  medianPace: Maybe;
  medianHeartRate: Maybe;
  strengthSessions: number;
  longestKm: Maybe;
};
export type Evidence = {
  id: string;
  date: string;
  value: Maybe;
  comparedWith: string | null;
  comparedDate: string | null;
  comparedValue: Maybe;
  outlier: boolean;
};
export type Spread = {
  median: number;
  q1: number;
  q3: number;
  iqr: Maybe;
  mad: Maybe;
  outliers: number;
};
export type Sample = {
  unit: string;
  available: number;
  valid: number;
  minimum: number;
  missing: number;
  excluded: number;
};
export type Insight = {
  code: string;
  topic: string;
  title: string;
  unit: string;
  method: string;
  criteria: string;
  status: "Favorable" | "Review" | "Unclear" | "Observed" | "Insufficient";
  interpretation: string;
  blocker: string | null;
  limitations: string[];
  samples: Sample[];
  evidence: Evidence[];
  value: Maybe;
  baseline: Maybe;
  difference: Maybe;
  changePercent: Maybe;
  distribution: Spread | null;
  referenceDistribution: Spread | null;
  sensitivity: { stable: boolean; agreement: number } | null;
  timeCoverage: {
    group: string;
    days: number;
    weeks: number;
    minimumDays: number;
    missingDays: number;
  }[];
  weeklyValues: { monday: string; sessions: number; value: number }[];
};
export type Continuity = {
  activeDays: number;
  longestStreak: number;
  recordedWeeks: number;
  calendarWeeks: number;
  daysSinceLast: Maybe;
  gaps: {
    last: string;
    return: string;
    daysWithoutRecord: number;
    priorStreak: number;
    priorWeek: Volume;
    medianRpe: Maybe;
    exclusion: string | null;
    before: Evidence;
    after: Evidence;
    paceChange: Maybe;
  }[];
};
type PersonalRecord = {
  activityId: string;
  date: string;
  value: number;
} | null;
type Exercise = {
  name: string;
  sessions: number;
  sets: number;
  withWeight: number;
  volumeKg: Maybe;
  comparisons: Insight[];
  prs: Record<
    | "heaviestWeight"
    | "mostRepsAtAnyWeight"
    | "highestSetVolume"
    | "highestSessionVolume",
    PersonalRecord
  >;
};
export type FitTrend = {
  valid: number;
  latest: Evidence | null;
  best: Evidence | null;
  trend: Insight;
};
export type FitReport = {
  sessions: number;
  pending: number;
  efficiency: Evidence | null;
  continuous: FitTrend;
  drift: FitTrend;
  halves: { seconds: number; first: number; second: number } | null;
  recovery: FitTrend;
  regularity: FitTrend;
  recoverySeconds: number;
  minimumDriftSeconds: number;
  intervals: {
    run: Evidence;
    efforts: {
      ms: number;
      cm: Maybe;
      finish: Maybe;
      after: Maybe;
      drop: Maybe;
    }[];
    regularity: {
      equalTime: boolean;
      numbers: number[];
      spreadPercent: number;
    } | null;
  } | null;
  zones: {
    bounds: number[];
    timeMs: number[];
    belowMs: number;
    timerMs: number;
    compatible: number;
    changed: number;
  } | null;
};
export type Report = {
  fit?: FitReport | null;
  period: Period;
  totals: Volume;
  sports: { type: ActivityType; totals: Volume }[];
  weeks: Week[];
  training: {
    loadBlocks: { range: Range; totals: Volume }[];
    all: Continuity;
    running: Continuity;
  };
  endurance: {
    runs: number;
    longest: Evidence | null;
    milestones: {
      km: number;
      count: number;
      withWalking: number;
      unknownWalking: number;
      latest: Evidence | null;
    }[];
    runningSeconds: Maybe;
    percentOfTotal: Maybe;
    percentOfClassified: Maybe;
    unclassifiedSeconds: Maybe;
    stoppedSeconds: Maybe;
    withWalking: number;
    withoutWalking: number;
    unknownWalking: number;
    latest: Evidence[];
  };
  strength: {
    sessions: number;
    activeWeeks: number;
    detailsRequested: boolean;
    exerciseCount: Maybe;
    exercises: Exercise[];
  };
  coverage: { field: string; valid: number; total: number }[];
  insights: Insight[];
  highlights: string[];
  limitations: string[];
};
