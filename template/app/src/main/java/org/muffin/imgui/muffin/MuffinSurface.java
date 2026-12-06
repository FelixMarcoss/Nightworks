package org.muffin.imgui.muffin;

import android.content.Context;
import android.graphics.PixelFormat;
import android.opengl.GLSurfaceView;
import android.opengl.GLSurfaceView.Renderer;
import android.view.Surface;

import javax.microedition.khronos.egl.EGLConfig;
import javax.microedition.khronos.opengles.GL10;

public class MuffinSurface extends GLSurfaceView implements Renderer {

    //Native
    public static native void Init(Surface surface);

    public static native boolean Initialized();

    public static native void SurfaceChanged(GL10 gl, int width, int height);

    public static native void Tick(MuffinSurface imGuiSurface);

    public static native void Shutdown();

    // Toque sem hook: o TouchBridge entrega os MotionEvent da janela do jogo ao ImGui.
    /** action = MotionEvent.ACTION_* (0 down, 1 up, 2 move, 3 cancel); x/y em pixels da tela. */
    public static native void Touch(int action, float x, float y);

    /** true se (x,y) esta sobre a janela do menu (ou ha popup aberto). */
    public static native boolean IsOverMenu(float x, float y);

    /** true se o hook nativo de libinput esta ativo (entao o Java nao deve enviar toques). */
    public static native boolean InputHooked();

    public MuffinSurface(Context context) {
        super(context);
        setEGLConfigChooser(8, 8, 8, 8, 16, 0);
        getHolder().setFormat(PixelFormat.TRANSLUCENT);
        setEGLContextClientVersion(3);
        setRenderer(this);
    }

    public static void tryShutdown() {
        if (Initialized())
            Shutdown();
    }

    @Override
    public void onSurfaceCreated(GL10 gl, EGLConfig config) {
        Init(getHolder().getSurface());
    }

    @Override
    public void onSurfaceChanged(GL10 gl, int width, int height) {
        SurfaceChanged(gl, width, height);
    }

    @Override
    public void onDrawFrame(GL10 gl) {
        Tick(this);
    }

    @Override
    protected void onDetachedFromWindow() {
        super.onDetachedFromWindow();
        tryShutdown();
    }

}
