import android.os.SystemClock;
import android.view.InputDevice;
import android.view.InputEvent;
import android.view.MotionEvent;
import java.lang.reflect.Method;

/**
 * Feeds every fling of a feed check from ONE process, the same for every app (no process start per fling):
 * the touch events go in through InputManager, the path `adb shell input swipe` uses, with the same move speed.
 * Built by build.sh into fling.dex; run on the phone with
 *   CLASSPATH=/data/local/tmp/listbench-fling.dex app_process / Fling count period_ms x y_from y_to duration_ms
 *   CLASSPATH=/data/local/tmp/listbench-fling.dex app_process / Fling clock
 * Prints "fling N at <CLOCK_MONOTONIC ns>" per fling; "clock" prints wall clock and monotonic clock in ns.
 */
public final class Fling {
    private static final long STEP_MS = 8;

    public static void main(String[] args) throws Exception {
        if (args.length == 1 && args[0].equals("clock")) {
            System.out.println(System.currentTimeMillis() * 1_000_000L + " " + System.nanoTime());
            return;
        }
        int count = Integer.parseInt(args[0]);
        long period = Long.parseLong(args[1]);
        float x = Float.parseFloat(args[2]), from = Float.parseFloat(args[3]), to = Float.parseFloat(args[4]);
        long duration = Long.parseLong(args[5]);

        Object manager = Class.forName("android.hardware.input.InputManager").getMethod("getInstance").invoke(null);
        Method inject = manager.getClass().getMethod("injectInputEvent", InputEvent.class, int.class);

        long start = SystemClock.uptimeMillis() + 100;
        for (int i = 0; i < count; i++) {
            long down = start + i * period;
            sleepUntil(down);
            System.out.println("fling " + (i + 1) + " at " + System.nanoTime());
            send(manager, inject, down, down, MotionEvent.ACTION_DOWN, x, from);
            for (long t = STEP_MS; t < duration; t += STEP_MS) {
                sleepUntil(down + t);
                send(manager, inject, down, down + t, MotionEvent.ACTION_MOVE, x, from + (to - from) * t / duration);
            }
            sleepUntil(down + duration);
            send(manager, inject, down, down + duration, MotionEvent.ACTION_MOVE, x, to);
            send(manager, inject, down, down + duration, MotionEvent.ACTION_UP, x, to);
        }
    }

    private static void send(Object manager, Method inject, long down, long at, int action, float x, float y) throws Exception {
        MotionEvent e = MotionEvent.obtain(down, at, action, x, y, 1f, 1f, 0, 1f, 1f, 0, 0);
        e.setSource(InputDevice.SOURCE_TOUCHSCREEN);
        inject.invoke(manager, e, 0); // 0 = async, as `input swipe`
        e.recycle();
    }

    private static void sleepUntil(long uptimeMs) throws InterruptedException {
        long wait = uptimeMs - SystemClock.uptimeMillis();
        if (wait > 0) Thread.sleep(wait);
    }
}
