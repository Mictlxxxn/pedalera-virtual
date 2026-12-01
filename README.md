# Mictlxn Guitar Amp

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
.\publicar.ps1 -Version 1.1.0 -Notas "Qué cambió en esta versión"
```

El script confirma los cambios pendientes, crea la etiqueta `v1.1.0` y la sube. **GitHub Actions** se encarga del resto
en la nube (ver `.github/workflows/compilar-y-publicar.yml`): compila en modo Release autocontenido, ejecuta la
autoprueba, empaqueta con Velopack (con deltas respecto a la versión anterior) y publica la release. Nada se compila ni
se ejecuta en tu PC, lo que importa en equipos con Smart App Control o directivas de empresa que bloquean ejecutables
sin firma. Cada push a `main` también compila y pasa la autoprueba, aunque no publique nada.

Si prefieres hacerlo en local: `.\publicar.ps1 -Version 1.1.0 -Local -Subir -Notas "..."` (requiere .NET 9 SDK,
`dotnet tool install -g vpk` y GitHub CLI autenticado).

### Nota sobre Smart App Control

La app no está firmada con un certificado de código. En PCs con Smart App Control activado (habitual en instalaciones
nuevas de Windows 11) o con directivas de empresa, Windows puede bloquear el ejecutable. En una PC personal se puede
desactivar Smart App Control en Seguridad de Windows > Control de aplicaciones y navegador. La solución definitiva es
firmar la app: el pipeline ya firma automáticamente en cuanto existen las credenciales. Las rutas para conseguir un
certificado y los pasos exactos están en [FIRMA.md](FIRMA.md).

Opciones de línea de comandos útiles:

| Opción | Qué hace |
|---|---|
| `--demo` | Arranca el audio con el riff de demostración activado (para probar sin guitarra). |
| `--autostart` | Arranca el audio al abrir, con los últimos dispositivos por defecto. |
| `--selftest salida.txt` | Pasa el riff por todos los presets y pedales sin tarjeta de sonido y escribe un informe. |
| `--screenshot captura.png` | Abre la ventana, guarda una captura PNG y sale. GitHub Actions la adjunta a cada compilación para revisar la interfaz. |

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
- **Grabador** a WAV de 24 bits en `Documentos\Mictlxn Guitar Amp\Grabaciones`: guarda la señal procesada y, en un segundo
  archivo, la señal limpia para reprocesarla después con otro sonido. La escritura va en un hilo aparte para no cortar el audio.
- **Metrónomo** con tap tempo, compás de 2/4, 3/4, 4/4 o 6/8, acento en el primer tiempo, tres sonidos e indicador visual.
  El clic se mezcla en la salida pero no entra en las grabaciones.
- **Batería** sintetizada (bombo, caja, hi-hats, toms, crash y ride) con secuenciador de 16 pasos por compás y hasta
  4 compases, swing, 18 ritmos de fábrica por género (rock, metal, punk, blues, pop, funk, reggae, práctica) y ritmos
  propios editables en la rejilla y guardados en `%AppData%\PedaleraVirtual\Ritmos`. También reproduce en bucle un
  loop WAV propio. El tempo es el mismo del metrónomo. Al grabar con la batería sonando se guarda la mezcla
  guitarra + batería y, aparte, la guitarra sola, para poder armar canciones por capas.
- **Looper** al final de la cadena: graba un loop de guitarra procesada de hasta 60 s, lo repite y permite sobregrabar
  capas con deshacer de la última. Con la batería sonando, grabar, cerrar y sobregrabar se alinean al inicio de compás.
  El loop entra en las grabaciones junto con la guitarra.
- **Canciones por secciones:** en modo "Canción" encadenas secciones (intro, verso, coro, puente, final), cada una con su
  ritmo y número de repeticiones, con bucle opcional o parada al final. Se guardan en `%AppData%\PedaleraVirtual\Canciones`
  y hay tres de demostración (rock, metal y blues de 12 compases). La rejilla edita la sección seleccionada y la que suena
  se resalta.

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
