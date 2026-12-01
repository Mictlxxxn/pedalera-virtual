# Pedalera Virtual

Emulador de pedalera, amplificadores y microfoneo para guitarra eléctrica en Windows.
Aplicación de escritorio nativa en C# (.NET 9, WPF, NAudio) con procesamiento en tiempo real.

## Cómo instalarla en otra PC o laptop

- **Instalador:** copia `Releases\PedaleraVirtual-win-Setup.exe` a la otra máquina y ejecútalo. No necesita tener .NET
  instalado; crea accesos directos en el escritorio y el menú Inicio, y se desinstala desde Configuración > Aplicaciones.
  La app instalada **se actualiza sola**: al abrirse busca versiones nuevas en GitHub, las descarga en segundo plano y
  el botón "Buscar actualizaciones" se pone verde para reiniciar con la nueva versión.
- **Portable:** `Releases\PedaleraVirtual-win-Portable.zip` se descomprime y se ejecuta sin instalar, pero no recibe
  actualizaciones automáticas.
- **Desde el código:** en la carpeta `PedaleraVirtual` ejecuta `dotnet run -c Release`.

## Cómo publicar una versión nueva

Desde esta carpeta, con el número de versión siguiente:

```powershell
.\publicar.ps1 -Version 1.0.1 -Subir -Notas "Qué cambió en esta versión"
```

El script compila en modo Release autocontenido, empaqueta con Velopack y, con `-Subir`, crea la release en GitHub
(repositorio `Mictlxxxn/pedalera-virtual`, usando la sesión de GitHub CLI). Sin `-Subir` solo genera los archivos en
`Releases\`. Requiere `dotnet tool install -g vpk` una sola vez.

Opciones de línea de comandos útiles:

| Opción | Qué hace |
|---|---|
| `--demo` | Arranca el audio con el riff de demostración activado (para probar sin guitarra). |
| `--autostart` | Arranca el audio al abrir, con los últimos dispositivos por defecto. |
| `--selftest salida.txt` | Pasa el riff por todos los presets y pedales sin tarjeta de sonido y escribe un informe. |

## Conectar la guitarra

1. Conecta la guitarra a una **interfaz de audio USB** (Focusrite Scarlett, Behringer UMC, etc.) o, provisionalmente, a la entrada de micrófono de la PC con un adaptador de 6,3 mm a 3,5 mm.
2. En la barra superior elige **Driver**, **Entrada** (la interfaz o el micrófono) y **Salida** (auriculares o altavoces).
3. Deja **Modo exclusivo** activado y **Buffer** en 10 ms. Si escuchas cortes, sube a 15 o 20 ms.
4. Pulsa **Iniciar audio** y ajusta el knob **Entrada** hasta que el medidor llegue al amarillo cuando toques fuerte.

Si tu interfaz trae driver **ASIO**, elige `ASIO` en Driver: es la latencia más baja posible. Sin interfaz puedes instalar
ASIO4ALL para usar la tarjeta Realtek con ASIO.

## Qué incluye

- **14 pedales:** Noise Gate, Compressor, Clean Boost, Overdrive (Tube Screamer), Distortion (DS-1 / RAT), Fuzz (germanio),
  Equalizer paramétrico, Wah (manual y auto), Chorus, Flanger, Phaser, Tremolo, Delay (digital / analógico / cinta) y Reverb.
  Cada pedal se puede encender con el footswitch, reordenar y colocar delante del ampli o en el loop de efectos.
- **13 amplificadores** inspirados en Fender Twin, Deluxe Reverb, Tweed '57, Bassman, Vox AC30, Marshall Plexi y JCM800,
  Soldano SLO, Mesa Dual Rectifier, Peavey 5150, Orange Rockerverb, Hiwatt DR103 y Roland JC-120, con sobremuestreo 2x
  en las etapas de saturación, pila de tonos propia de cada modelo, presencia y compresión de etapa de potencia.
- **9 gabinetes** (1x12 a 4x12, abiertos y cerrados) y **7 micrófonos** (SM57, MD421, e609, R-121, M160, U87, C414).
  Dos micrófonos mezclables, posición centro/borde del cono, distancia y sala. También puedes cargar una **IR real** (.wav).
- **33 presets** inspirados en guitarristas y bandas (Hendrix, Gilmour, SRV, Slash, Van Halen, Brian May, Metallica,
  Pantera, Nirvana, U2, The Police, Santana, Radiohead y más), con buscador por artista, canción o estilo.
  Tus propios presets se guardan en `%AppData%\PedaleraVirtual\Presets`.
- **Afinador cromático**, medidores de entrada y salida, riff de demostración sintetizado y reproducción de pistas DI.

## Estructura del código

```
PedaleraVirtual/
  Audio/      Motor WASAPI/ASIO, buffer circular, afinador, riff demo, carga de WAV
  Dsp/        Filtros, parámetros, cadena de señal
    Effects/  Los 14 pedales
    Amps/     Modelos y simulador de amplificador
    Cabs/     Gabinetes, micrófonos y convolución particionada para IR
  Presets/    Formato JSON, gestor y presets de fábrica
  UI/         Knob, medidor, conversores y ViewModel principal
  Themes/     Tema oscuro
  SelfTest.cs Autoprueba sin tarjeta de sonido
```
