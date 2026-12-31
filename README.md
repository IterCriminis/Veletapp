# Veletapp

[English](README.en.md)

Un solo programa para el teclado, el ratón y los auriculares, en lugar de uno por marca. Nació para el Mountain Everest Max, cuyo fabricante dejó de mantener el suyo, y hoy también maneja aparatos de Logitech y Corsair.

![Portada de Veletapp](docs/inicio.jpg)

## Qué hace

- **Luces de la habitación** (Philips Hue, Yeelight, Govee) que saben dónde están respecto al monitor. Las tiras LED se colocan sobre un dibujo de la pantalla y, si el modelo lo permite, cada tramo lleva su color.
- **Corrige cada auricular según su modelo:** miles de ellos, con las mediciones del proyecto [AutoEq](https://github.com/jaakkopasanen/AutoEq) (MIT).
- **Avisa de firmware nuevo** en Logitech, según sus notas oficiales; en Corsair muestra tu versión y abre su herramienta oficial. Veletapp nunca instala firmware.
- **Perfiles por juego** (Counter-Strike 2, League of Legends, Dota 2, VALORANT, Fortnite y más) **o por tipo de juego** con un clic, y otros desde un enlace.
- **Luces que siguen la pantalla** en cualquier juego, y otros doce efectos. Reconoce más de mil juegos y adapta la rapidez y la oscuridad a cada tipo; si quieres, deja fijas las teclas del juego.
- **Teclas a tu gusto:** abrir programas, atajos, macros, textos, OBS, Discord o Spotify, con una función al pulsar y otra al mantener.
- **Sensibilidad y frecuencia del ratón**, con niveles y un ajuste distinto para cada juego. La frecuencia puede subir sola al jugar y bajar después.
- **Ecualizador que cambia solo según el juego**, en cualquier auricular. Usa [Equalizer APO](https://sourceforge.net/projects/equalizerapo/).
- **Todas las baterías en un sitio**, también las de aparatos Bluetooth y mandos, con icono junto al reloj.
- **Luces según la partida** en Counter-Strike 2, Dota 2, League of Legends, Rocket League y War Thunder: vida, munición o maná, la bomba, el marcador y los goles, o el combustible y la potencia. Usa solo los datos que cada juego ofrece, sin tocar su memoria.
- **Datos en F1 a F12** sobre cualquier efecto: temperatura, batería del ratón, volumen y más.
- **Plugin para Stream Deck**, que también enseña la canción de Spotify.

No pide cuenta, no envía datos tuyos y no necesita permisos de administrador. Una vez al día consulta las páginas de Logitech y Corsair y la de Veletapp en GitHub por si hay algo nuevo, y descarga de AutoEq la medición de tus auriculares. Se apaga en Ajustes, «Consultar internet».

La ventana está en español e inglés y elige el idioma de Windows. Para añadir otro, traduce [`Idiomas/en.txt`](Idiomas/en.txt): es un archivo de texto y no hace falta programar.

## Instalar

1. Descarga `Veletapp.zip` de la última versión publicada y descomprímelo en una carpeta tuya.
2. Cierra el programa del fabricante: dos a la vez se pelean por el mismo aparato.
3. Abre `Veletapp.exe`.

El programa no está firmado, así que Windows puede avisar la primera vez. Para no fiarte a ciegas, cada versión se compila en público en la pestaña Actions y lleva su huella SHA-256.

Necesita Windows 10 u 11 de 64 bits. Los ajustes se guardan en la carpeta `datos`, junto al programa.

## Qué aparatos controla

| Aparato | Estado |
| --- | --- |
| Mountain Everest Max (europeo, distribución española) | Probado a diario |
| Logitech PRO X 2 (Superlight 2) con receptor Lightspeed | Probado a diario |
| Corsair Virtuoso RGB Wireless | Probado a diario |
| Baterías Bluetooth y mando Xbox | Probado |
| Otros ratones, teclados y auriculares Logitech con HID++ 2.0 | Programado, sin probar |
| Más de cien identificadores de ratones, teclados y auriculares Corsair | Programado, sin probar |
| Más de cien ratones y teclados Razer | Programado, sin probar |
| Teclas con pantalla del Corsair Galleon 100 SD y pantalla de los Vanguard | Programado, sin probar |
| Más de setenta ratones y teclados ASUS ROG y TUF | Programado, sin probar |
| Batería de los SteelSeries Arctis, Aerox y Prime inalámbricos | Programado, sin probar |
| Auriculares Fractal Scape: batería, luces y ecualizador propio | Programado, sin probar |
| Mandos de PlayStation y Switch | Programado, sin probar |
| Philips Hue, Yeelight y Govee | Programado, sin probar con lámparas reales |

La [lista completa](docs/DISPOSITIVOS.md) dice qué se puede hacer con cada uno. Si tienes uno de los que faltan, [cuéntanos cómo te va](../../issues/new/choose): el informe que pide se copia desde Ajustes y no lleva datos personales.

## Cómo se ha hecho

Está escrito desde cero en C# con .NET 8 y WPF, sin ninguna biblioteca externa. Es un único `.exe` que habla directamente con los aparatos por USB, sin controladores propios ni permisos de administrador.

- **Teclado, ratón y auriculares:** mensajes HID, el mismo idioma que usan los programas de cada marca. En Logitech es HID++ 2.0; en Corsair, su protocolo Bragi y el anterior.
- **Luces que siguen la pantalla:** la gráfica entrega una copia diminuta de la imagen (Desktop Duplication), se promedia en luz lineal y cada tecla recibe el color de su zona. La imagen no se guarda ni sale del PC.
- **Sonido por juego:** Veletapp mira qué programa está delante y escribe la configuración de Equalizer APO. La corrección de cada auricular sale de AutoEq.
- **Lámparas:** órdenes por la red de casa, sin pasar por la nube del fabricante.
- **Pantallas del teclado:** las imágenes se convierten y se mandan al propio teclado.

**Hecho con inteligencia artificial.** El código lo ha escrito Claude, de Anthropic, a partir de las ideas, las pruebas y las correcciones de [IterCriminis](https://github.com/IterCriminis) con sus aparatos. Se dice aquí para que cada cual lo valore: lo marcado como «sin probar» necesita ojos humanos, y las revisiones son bienvenidas.

| Carpeta | Qué hay |
| --- | --- |
| `Devices` | Ratones, teclados, auriculares, mandos, lámparas y firmware |
| `Keyboard` | El Everest Max |
| `Lighting` | Efectos y captura de pantalla |
| `Sound` | Ecualizador y corrección |
| `Core` | Ajustes, acciones y perfiles |
| `UI` | La ventana |
| `StreamDeck` | El plugin |
| `tests` | Pruebas automáticas, sin necesidad de aparatos |

## Límites

- Mientras Veletapp lleva las luces de un aparato Corsair, alguna tecla especial puede no responder. Por eso viene apagado.
- Las letras del dibujo salen de tu Windows, pero la forma de EE. UU. del Everest Max no se ha probado con uno delante.
- Las teclas con pantalla no muestran datos en directo: cada imagen tarda unos 20 segundos en grabarse y gasta la memoria del teclado.
- Veletapp no actualiza el firmware de nada.

## Compilar

Con el [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) en Windows:

```
dotnet publish Veletapp.csproj -c Release -o app
dotnet run --project tests/tests.csproj
```

## Agradecimientos y licencia

Los protocolos se conocen gracias a [K2](https://github.com/FrankieDedo/k2) y a los proyectos de Base Camp para Linux (Mountain), [Solaar](https://github.com/pwr-Solaar/Solaar) (Logitech), [OpenLinkHub](https://github.com/jurkovic-nikola/OpenLinkHub) (Corsair), [OpenRazer](https://github.com/openrazer/openrazer) (Razer), [G-Helper](https://github.com/seerge/g-helper) (ASUS), [rivalcfg](https://github.com/flozz/rivalcfg) (SteelSeries), [HeadsetControl](https://github.com/Sapd/HeadsetControl) (auriculares), [ajuste](https://github.com/kddlb/ajuste), [Scape Local](https://github.com/S0LT4U/scape-local) y [fractal-scape-protocol](https://github.com/rhys-saldanha/fractal-scape-protocol) (Fractal Scape), [node-elgato-stream-deck](https://github.com/Julusian/node-elgato-stream-deck) (Galleon 100 SD), [KeychronNapeBatteryWidget](https://github.com/gtun/KeychronNapeBatteryWidget) (pantalla del Vanguard) y [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) (teclados ASUS y tiras Govee).

Licencia [GPL 3.0](LICENSE). Proyecto independiente, sin relación con Mountain, Logitech, Corsair, Elgato ni las demás marcas citadas, que son de sus dueños. Úsalo bajo tu responsabilidad.
