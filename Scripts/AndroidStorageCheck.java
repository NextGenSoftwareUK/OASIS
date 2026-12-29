package one.oasisomniverse.edge;

import android.content.SharedPreferences;
import java.lang.reflect.Proxy;

public final class AndroidStorageCheck {
    private static void check(boolean persisted) {
        int[] commits = {0};
        SharedPreferences.Editor editor = (SharedPreferences.Editor)Proxy.newProxyInstance(
            AndroidStorageCheck.class.getClassLoader(), new Class<?>[]{SharedPreferences.Editor.class},
            (proxy, method, args) -> {
                if (!"commit".equals(method.getName())) throw new AssertionError(method);
                commits[0]++;
                return persisted;
            });
        try {
            SecureSessionStore.commitOrThrow(editor);
            if (!persisted) throw new AssertionError("False success after a failed disk write");
        } catch (IllegalStateException failure) {
            if (persisted) throw failure;
        }
        if (commits[0] != 1) throw new AssertionError("Expected one commit");
    }

    public static void main(String[] args) {
        check(true);
        check(false);
        System.out.println("Android protected storage commit checks passed");
    }
}
