package com.cloudex.pvp;

import java.util.HashMap;
import java.util.Map;

final class Cadence {
    private final long ecart, reserve;
    private final Map<Object, Long> jusqua = new HashMap<>();

    Cadence(long ecart, int nombre) { this.ecart = ecart; reserve = ecart * nombre; }

    synchronized boolean passe(Object qui) {
        long t = System.nanoTime() / 1000000;
        jusqua.values().removeIf(x -> x <= t);
        long j = jusqua.getOrDefault(qui, t) + ecart;
        if (j - t > reserve) return false;
        jusqua.put(qui, j);
        return true;
    }
}
