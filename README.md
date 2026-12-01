<p align="center"><img src="docs/icono.png" width="96" alt="PadMorph"></p>

<h1 align="center">PadMorph</h1>
<p align="center"><b>Convierte cualquier mando en un mando de Xbox o PlayStation con un solo clic.</b></p>

<p align="center"><img src="docs/captura.png" width="820" alt="Ventana de PadMorph"></p>

¿Tienes un mando de Switch y el juego solo entiende Xbox? ¿Te gustan los botones de PlayStation pero usas un mando de Xbox? PadMorph detecta tu mando al conectarlo y lo presenta a los juegos como el mando que tú prefieras.

## Qué hace

- **Detecta solo** el mando que conectes: Xbox 360, Xbox One / Series, PS3, PS4, PS5, Switch Pro, Joy-Con, GameCube y miles de genéricos.
- **Un clic** y tus juegos ven un mando de **Xbox Series, Xbox 360, PS5, PS4, PS3 o PS2**.
- **Sigue funcionando con la ventana cerrada**: vive en la bandeja, junto al reloj.
- **Se inicia con Windows**, sin ventana, y vuelve a mapear tu mando en cuanto lo conectas.
- **Vibración**: los juegos hacen vibrar tu mando real.
- **Prueba en directo**: ves los botones iluminarse tal como los recibirá el juego.
- **Mandos de Nintendo**: eliges si A es el botón de abajo (por posición) o el que pone «A» (por letra).
- **No molesta a tus juegos**: el mando se lee en un hilo propio con temporizador de alta precisión, sin subir la resolución del reloj de Windows. Medido en un PC de 16 hilos, con un mando mapeado a 500 Hz y la app en la bandeja: 0,03 % de CPU en reposo, 0,05 % con el stick moviéndose sin parar, y unos 47 MB de memoria en uso.

## Instalar

**Recomendado:** descarga `PadMorph-Setup-<versión>.exe` de [Releases](../../releases) y ábrelo. Instala PadMorph y, si te faltan, los dos drivers que necesita:
- [ViGEmBus](https://github.com/nefarius/ViGEmBus): crea el mando virtual;
- [HidHide](https://github.com/nefarius/HidHide): esconde tu mando real a los juegos.

Pide permiso de administrador una sola vez. Al desinstalar, PadMorph te devuelve cualquier mando que hubiera escondido. Los drivers se quedan, porque otras apps también los usan.

**Versión portátil:** `PadMorph.exe` va suelto, sin instalar, pero entonces tienes que instalar tú ViGEmBus (obligatorio) y HidHide (recomendable). La app te avisa y te enlaza a sus páginas si faltan.

> El .exe no está firmado, así que Windows SmartScreen puede avisar la primera vez. Pulsa **Más información → Ejecutar de todas formas**.

## Usar

1. Conecta tu mando. Aparece a la izquierda.
2. Elige con qué mando quieres jugar.
3. Pulsa **Mapear con un clic**. Listo.

Cierra la ventana cuando quieras: el mapeo sigue activo. Para salir del todo, haz clic derecho en el icono de la bandeja y elige **Salir**.

## Limitaciones (sinceras)

- **Windows solo puede emular dos mandos**: el Xbox 360 y el DualShock 4. Por eso «Xbox Series» llega como un 360 (los juegos no notan la diferencia), y «PS5», «PS3» y «PS2» llegan como un DualShock 4. Los juegos muestran botones de PlayStation, pero no hay gatillos adaptativos de DualSense.
- **Los mandos Xbox no se pueden ocultar del todo.** XInput no pasa por HidHide, así que los juegos que usan XInput verán tu mando real y el virtual. Si un juego reacciona doble, elige el mando virtual en sus opciones. Con mandos de PlayStation, Switch o genéricos esto no pasa.
- **Probado hasta ahora** con un mando PowerA de Xbox Series: detección, mando virtual Xbox 360 y DualShock 4, vibración y ocultado con HidHide. Todavía no se han probado a mano los mandos de PlayStation y Switch.
- **ViGEmBus ya no recibe actualizaciones**, aunque sigue funcionando en Windows 10 y 11. Lo usan DS4Windows, Steam y muchas otras apps.

## Seguridad: tu mando nunca se queda escondido

Todo lo que PadMorph esconde con HidHide queda apuntado. Se vuelve a mostrar al detener el mapeo, al salir de la app y en el siguiente arranque, por si la app se cerró de golpe. Si aun así necesitas recuperarlo a mano, abre «HidHide Configuration Client» y quita el mando de la lista.

## Compilar

Necesitas el SDK de .NET 9.

Necesitas también [Inno Setup 6](https://jrsoftware.org/isinfo.php) para el instalador. Este script descarga los instaladores oficiales de los drivers, comprueba su firma y crea `dist\PadMorph.exe` y `dist\PadMorph-Setup-<versión>.exe`:

```powershell
powershell -ExecutionPolicy Bypass -File installer\build.ps1
```

| Pieza | Para qué |
|---|---|
| [SDL3](https://libsdl.org) (vía `ppy.SDL3-CS`) | Leer cualquier mando con una disposición estándar |
| [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) | Crear el mando virtual |
| [WPF-UI](https://github.com/lepoco/wpfui) | Interfaz estilo Windows 11 |
| [HidHide](https://github.com/nefarius/HidHide) (opcional) | Esconder el mando real a los juegos |

Los ajustes y un pequeño registro se guardan en `%APPDATA%\PadMorph`.

## Licencia

MIT. SDL3 usa la licencia zlib; ViGEm.NET y WPF-UI usan MIT.
