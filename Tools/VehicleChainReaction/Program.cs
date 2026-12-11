using Driving;
static void Check(bool condition,string message) { if(!condition)throw new Exception(message); }
var chain=new VehicleChainReaction();
Check(!chain.IsDue(10000),"An unarmed car must not explode.");
Check(chain.TrySchedule(.05f,.1f,10,.5f),"A very close neighbour must arm on a successful roll.");
Check(!chain.IsDue(10.49f) && chain.IsDue(10.5f),"Chain reaction must bypass fire stages after its short delay.");
Check(!chain.TrySchedule(0,0,10.1f,0),"A second blast must not queue or postpone another explosion.");
chain.Clear();Check(!chain.IsDue(10000),"Restore/disable must cancel a pending explosion.");
Check(!chain.TrySchedule(.51f,0,10,0),"A car beyond half a metre must not get the direct explosion path.");
Check(!chain.TrySchedule(.1f,.9f,10,0),"Failed probability roll must preserve normal fire behaviour.");
Check(chain.TrySchedule(.5f,.899f,10,0),"Half-metre boundary must be eligible.");
Check(!chain.IsDue(10.249f) && chain.IsDue(10.25f),"Minimum delay is 0.25 seconds.");
chain.Clear();Check(chain.TrySchedule(0,0,10,1),"Touching cars must be eligible.");
Check(!chain.IsDue(10.749f) && chain.IsDue(10.75f),"Maximum delay is 0.75 seconds.");
chain.Clear();
Check(!chain.TrySchedule(float.NaN,0,10,0) && !chain.TrySchedule(float.PositiveInfinity,0,10,0) && !chain.TrySchedule(-1,0,10,0),"Invalid gaps must not arm.");
Check(!chain.TrySchedule(0,float.NaN,10,0) && !chain.TrySchedule(0,-1,10,0) && !chain.TrySchedule(0,0,float.NaN,0),"Invalid samples/time must not arm.");
int successes=0;
for(int i=0;i<1000;i++) { chain.Clear();if(chain.TrySchedule(.1f,i/1000f,10,.5f))successes++; }
Check(successes==900,"Exactly 90% of uniformly spaced samples must succeed.");
Console.WriteLine("PASS: proximity boundary, 90% chance, 0.25–0.75 s delay, single pending blast, reset/disable cancellation, invalid inputs. No Unity scene or asset loaded.");
