package org.muffin.imgui.muffin;

import android.app.Activity;
import android.util.Log;
import android.view.ActionMode;
import android.view.KeyEvent;
import android.view.Menu;
import android.view.MenuItem;
import android.view.MotionEvent;
import android.view.SearchEvent;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import android.view.accessibility.AccessibilityEvent;

/**
 * Entrega os toques da janela do jogo ao ImGui sem depender de hook nativo.
 *
 * Como funciona: troca o Window.Callback da activity por este wrapper. Todo toque passa por
 * dispatchTouchEvent antes de chegar na Unity. Se o toque COMECA sobre o menu, ele vai pro ImGui e e
 * consumido (o jogo nao ve); senao segue normalmente pro jogo. A overlay do menu e FLAG_NOT_TOUCHABLE,
 * entao ela nunca recebe toque por conta propria.
 *
 * Self-contained (sem R nem MainActivity) para poder ser injetado em outro app como o resto do pacote.
 */
final class TouchBridge implements Window.Callback {

    private static final String TAG = "MUFFIN";

    private final Window.Callback base;
    private boolean swallowing;   // o toque em andamento comecou sobre o menu

    private TouchBridge(Window.Callback base) {
        this.base = base;
    }

    /** Chame no thread principal (ex.: dentro do onCreate da activity). Idempotente. */
    static void attach(Activity activity) {
        try {
            Window window = activity.getWindow();
            Window.Callback current = window.getCallback();
            if (current == null || current instanceof TouchBridge) return;
            window.setCallback(new TouchBridge(current));
            Log.i(TAG, "TouchBridge instalado (toque via Java)");
        } catch (Throwable t) {
            Log.e(TAG, "TouchBridge falhou", t);
        }
    }

    @Override
    public boolean dispatchTouchEvent(MotionEvent ev) {
        try {
            // com o hook nativo ativo ele ja alimenta o ImGui; antes do GL existir nao ha o que tocar
            if (!MuffinSurface.InputHooked() && MuffinSurface.Initialized()) {
                final int action = ev.getActionMasked();
                if (action == MotionEvent.ACTION_DOWN) {
                    swallowing = MuffinSurface.IsOverMenu(ev.getRawX(), ev.getRawY());
                }
                if (swallowing) {
                    MuffinSurface.Touch(action, ev.getRawX(), ev.getRawY());
                    if (action == MotionEvent.ACTION_UP || action == MotionEvent.ACTION_CANCEL) {
                        swallowing = false;
                    }
                    return true;   // consumido: o jogo nao recebe o toque no menu
                }
            }
        } catch (Throwable t) {
            // nunca derrubar a entrada do jogo por causa do menu
            Log.e(TAG, "TouchBridge.dispatchTouchEvent", t);
            swallowing = false;
        }
        return base.dispatchTouchEvent(ev);
    }

    // ---- o resto so repassa ao callback original ----
    @Override public boolean dispatchKeyEvent(KeyEvent e) { return base.dispatchKeyEvent(e); }
    @Override public boolean dispatchKeyShortcutEvent(KeyEvent e) { return base.dispatchKeyShortcutEvent(e); }
    @Override public boolean dispatchTrackballEvent(MotionEvent e) { return base.dispatchTrackballEvent(e); }
    @Override public boolean dispatchGenericMotionEvent(MotionEvent e) { return base.dispatchGenericMotionEvent(e); }
    @Override public boolean dispatchPopulateAccessibilityEvent(AccessibilityEvent e) { return base.dispatchPopulateAccessibilityEvent(e); }
    @Override public View onCreatePanelView(int featureId) { return base.onCreatePanelView(featureId); }
    @Override public boolean onCreatePanelMenu(int featureId, Menu menu) { return base.onCreatePanelMenu(featureId, menu); }
    @Override public boolean onPreparePanel(int featureId, View view, Menu menu) { return base.onPreparePanel(featureId, view, menu); }
    @Override public boolean onMenuOpened(int featureId, Menu menu) { return base.onMenuOpened(featureId, menu); }
    @Override public boolean onMenuItemSelected(int featureId, MenuItem item) { return base.onMenuItemSelected(featureId, item); }
    @Override public void onWindowAttributesChanged(WindowManager.LayoutParams attrs) { base.onWindowAttributesChanged(attrs); }
    @Override public void onContentChanged() { base.onContentChanged(); }
    @Override public void onWindowFocusChanged(boolean hasFocus) { base.onWindowFocusChanged(hasFocus); }
    @Override public void onAttachedToWindow() { base.onAttachedToWindow(); }
    @Override public void onDetachedFromWindow() { base.onDetachedFromWindow(); }
    @Override public void onPanelClosed(int featureId, Menu menu) { base.onPanelClosed(featureId, menu); }
    @Override public boolean onSearchRequested() { return base.onSearchRequested(); }
    @Override public boolean onSearchRequested(SearchEvent searchEvent) { return base.onSearchRequested(searchEvent); }
    @Override public ActionMode onWindowStartingActionMode(ActionMode.Callback callback) { return base.onWindowStartingActionMode(callback); }
    @Override public ActionMode onWindowStartingActionMode(ActionMode.Callback callback, int type) { return base.onWindowStartingActionMode(callback, type); }
    @Override public void onActionModeStarted(ActionMode mode) { base.onActionModeStarted(mode); }
    @Override public void onActionModeFinished(ActionMode mode) { base.onActionModeFinished(mode); }
}
