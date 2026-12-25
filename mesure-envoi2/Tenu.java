import java.nio.*; import java.nio.channels.*; import java.nio.file.*; import java.util.Scanner;
// Tient une région ouverte comme le fait le jeu. Chaque ligne reçue : « ecrire », « forcer » ou « fermer ».
public class Tenu { public static void main(String[] a) throws Exception {
  FileChannel c = FileChannel.open(Paths.get(a[0]), StandardOpenOption.CREATE, StandardOpenOption.READ, StandardOpenOption.WRITE);
  Scanner s = new Scanner(System.in); int n = 0; System.out.println("ouvert"); System.out.flush();
  while (s.hasNextLine()) { String l = s.nextLine(); n++;
    if (l.startsWith("fermer")) { c.close(); System.out.println("fait"); System.out.flush(); return; }
    ByteBuffer b = ByteBuffer.allocate(4096); for (int i = 0; i < 1024; i++) b.putInt(n * 7919 + i); b.flip();
    c.write(b, 4096L * 100); b.rewind(); c.write(b, 4096L);
    if (l.startsWith("forcer")) c.force(true);
    System.out.println("fait"); System.out.flush(); } } }
