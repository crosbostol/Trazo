using Trazo.Rehearsal;

if (args is not ["--check"]) return 2;
await StoreChecks.RunAsync();
return 0;
