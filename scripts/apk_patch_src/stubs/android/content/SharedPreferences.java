package android.content;

public interface SharedPreferences {
    interface Editor {
        Editor clear();
        boolean commit();
    }
    Editor edit();
}
