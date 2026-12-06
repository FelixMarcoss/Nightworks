package org.muffin.imgui;

import android.os.Bundle;
import android.widget.TextView;

import androidx.appcompat.app.AppCompatActivity;

import org.muffin.imgui.databinding.ActivityMainBinding;
import org.muffin.imgui.muffin.Muffin;

public class MainActivity extends AppCompatActivity {

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        // Same call that gets injected into other apps (checks overlay permission, starts MuffinService).
        Muffin.start(this);

        ActivityMainBinding binding = ActivityMainBinding.inflate(getLayoutInflater());
        setContentView(binding.getRoot());

        TextView tv = binding.sampleText;
        tv.setText(stringFromJNI());
    }

    /**
     * Implemented by the 'imgui' native library (registered in Natives.h).
     */
    public native String stringFromJNI();

}
