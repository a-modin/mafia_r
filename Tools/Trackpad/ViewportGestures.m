#import <AppKit/AppKit.h>

// AppKit and Unity poll on the main thread. Keep callbacks entirely native
// so a Unity domain reload can never leave a dangling managed delegate.
typedef struct {
    float orbitX, orbitY, panX, panY, pinch;
    int handledScroll;
    float momentumX, momentumY;
} Gestures;

static Gestures pending;
static id monitor;

void StopViewportGestures(void) {
    if (monitor) [NSEvent removeMonitor:monitor];
    monitor = nil;
    pending = (Gestures){0};
}

void ReadViewportGestures(Gestures *output) {
    if (!monitor) {
        monitor = [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskScrollWheel | NSEventMaskMagnify
            handler:^NSEvent *(NSEvent *event) {
                if (!NSApp.active || event.window != NSApp.keyWindow) return event;
                if (event.type == NSEventTypeMagnify) {
                    pending.pinch += event.magnification;
                } else if (event.hasPreciseScrollingDeltas && (event.phase || event.momentumPhase)) {
                    pending.handledScroll = 1;
                    float sign = event.isDirectionInvertedFromDevice ? 1 : -1;
                    float x = sign * event.scrollingDeltaX;
                    float y = sign * event.scrollingDeltaY;
                    // AppKit supplies decaying deltas after lift-off. Shift may
                    // already be released, so let the viewport route these.
                    if (event.momentumPhase) {
                        pending.momentumX += x;
                        pending.momentumY += y;
                    } else {
                        pending.momentumX = pending.momentumY = 0;
                        if (event.modifierFlags & NSEventModifierFlagShift) {
                            pending.panX += x;
                            pending.panY += y;
                        } else {
                            pending.orbitX += x;
                            pending.orbitY += y;
                        }
                    }
                }
                return event;
            }];
    }
    *output = pending;
    pending = (Gestures){0};
}
