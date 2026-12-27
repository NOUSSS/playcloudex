package faux;
import java.lang.reflect.Proxy; import java.util.function.Consumer; import org.bukkit.Bukkit; import org.bukkit.event.*; import org.bukkit.event.server.ServerLoadEvent; import org.bukkit.plugin.java.JavaPlugin;
import org.geysermc.geyser.api.*; import org.geysermc.geyser.api.event.*; import org.geysermc.geyser.api.event.lifecycle.*;
// Un « Geyser-Spigot » de forme changée, selon FORME.
public final class Faux extends JavaPlugin implements Listener {
  static final String F = System.getenv("FORME"); static final java.util.List<Consumer<Object>> suite = new java.util.ArrayList<>();
  public void onLoad() {
    if (F.equals("sansapi")) return;
    Object bus = Proxy.newProxyInstance(Faux.class.getClassLoader(), new Class[]{EventBus.class}, (p, m, a) -> { if (m.getName().equals("subscribe")) { if (F.equals("evenement")) throw new NoClassDefFoundError("GeyserPostInitializeEvent"); suite.add((Consumer<Object>) a[a.length - 1]); } return null; });
    GeyserApi api = (GeyserApi) Proxy.newProxyInstance(Faux.class.getClassLoader(), new Class[]{GeyserApi.class}, (p, m, a) -> m.getName().equals("eventBus") ? bus : null);
    try { Class<?> g = Class.forName("org.geysermc.api.Geyser"); for (var m : g.getMethods()) if (m.getName().equals("set")) m.invoke(null, api); } catch (Exception e) { e.printStackTrace(); }
  }
  public void onEnable() {
    if (F.equals("aucun")) { Bukkit.getScheduler().runTask(this, this::demarrer); return; }
    getServer().getPluginManager().registerEvents(this, this);
    if (F.equals("deux")) getServer().getPluginManager().registerEvents(new Listener() { @EventHandler public void x(ServerLoadEvent e) { getLogger().info("deuxième écouteur"); } }, this);
  }
  @EventHandler public void charge(ServerLoadEvent e) { demarrer(); }
  void demarrer() {
    getLogger().info("démarrage sur le fil « " + Thread.currentThread().getName() + " »");
    boolean apart = !Bukkit.isPrimaryThread();
    if (F.equals("filjeu") && apart) throw new IllegalStateException("Asynchronous start!");
    if (F.equals("fige") && apart) try { Thread.sleep(1000000); } catch (InterruptedException e) { }
    for (var x : suite) x.accept(null);
    if (F.equals("rappelle") && apart) try { Bukkit.getScheduler().callSyncMethod(this, () -> 1).get(); } catch (Exception e) { throw new RuntimeException(e); }
    getLogger().info("démarré");
  }
}
