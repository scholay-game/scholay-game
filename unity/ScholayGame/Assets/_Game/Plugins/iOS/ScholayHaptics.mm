// 手机震动 on iPhone (Scripts/Runtime/Feel/HapticMotor.cs). Everything runs on a queue of its own, so the game never waits for the engine.
#import <CoreHaptics/CoreHaptics.h>
#import <Foundation/Foundation.h>
#if !__has_feature(objc_arc)
#error built with -fobjc-arc: see CompileFlags in the .meta
#endif

static CHHapticEngine* engine;
static BOOL running;
static NSMutableDictionary<NSNumber*, id<CHHapticPatternPlayer>>* players;
static id<CHHapticPatternPlayer> playing;

static dispatch_queue_t Line()
{
    static dispatch_queue_t line; static dispatch_once_t once;
    dispatch_once(&once, ^{ line = dispatch_queue_create("com.scholay.game.haptics", dispatch_queue_attr_make_with_qos_class(DISPATCH_QUEUE_SERIAL, QOS_CLASS_USER_INTERACTIVE, 0)); });
    return line;
}

static BOOL Ready()
{
    if (!engine)
    {
        NSError* error = nil;
        engine = [[CHHapticEngine alloc] initAndReturnError:&error];
        if (!engine) { NSLog(@"[haptics] %@", error.localizedDescription); return NO; }
        engine.playsHapticsOnly = YES;
        engine.autoShutdownEnabled = YES;
        players = [NSMutableDictionary dictionary];
        engine.stoppedHandler = ^(CHHapticEngineStoppedReason reason) { dispatch_async(Line(), ^{ running = NO; }); };
        engine.resetHandler = ^{ dispatch_async(Line(), ^{ running = NO; playing = nil; [players removeAllObjects]; }); };
    }
    if (!running) running = [engine startAndReturnError:nil];
    return running;
}

static CHHapticEvent* Event(float at, float length, float strength, float sharp)
{
    NSMutableArray* how = [NSMutableArray arrayWithObjects:
        [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:strength],
        [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:sharp], nil];
    if (length <= 0) return [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticTransient parameters:how relativeTime:at];
    return [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous parameters:how relativeTime:at duration:length];
}

extern "C" int ScholayHapticsAble() { return CHHapticEngine.capabilitiesForHardware.supportsHaptics ? 1 : 0; }

extern "C" void ScholayHapticsPlay(int kind, const float* beats, int count, float power)
{
    NSData* data = [NSData dataWithBytes:beats length:sizeof(float) * 4 * count];
    dispatch_async(Line(), ^{
        if (!Ready()) return;
        NSError* error = nil;
        int step = MAX(1, MIN(16, (int)ceilf(power * 16)));
        NSNumber* key = @(kind * 32 + step);
        id<CHHapticPatternPlayer> player = players[key];
        if (!player)
        {
            const float* b = (const float*)data.bytes; float much = step / 16.f;
            NSMutableArray* events = [NSMutableArray array];
            for (int i = 0; i < count; i++, b += 4)
            {
                if (b[1] <= 0) { [events addObject:Event(b[0], 0, b[2] * much, b[3])]; continue; }
                // a hum dies away: in steps, each its own, so it leaves the tap that began it alone
                int steps = MAX(2, (int)(b[1] / .03f + .5f));
                for (int s = 0; s < steps; s++) [events addObject:Event(b[0] + b[1] * s / steps, b[1] / steps, b[2] * much * (1 - .8f * s / steps), b[3])];
            }
            CHHapticPattern* pattern = [[CHHapticPattern alloc] initWithEvents:events parameters:@[] error:&error];
            player = pattern ? [engine createPlayerWithPattern:pattern error:&error] : nil;
            if (!player) { NSLog(@"[haptics] %@", error.localizedDescription); return; }
            players[key] = player;
        }
        if (playing && playing != player) [playing stopAtTime:0 error:nil];
        if (![player startAtTime:0 error:&error]) { NSLog(@"[haptics] %@", error.localizedDescription); running = NO; playing = nil; return; }
        playing = player;
    });
}

extern "C" void ScholayHapticsStop()
{
    dispatch_async(Line(), ^{ [playing stopAtTime:0 error:nil]; playing = nil; });
}
