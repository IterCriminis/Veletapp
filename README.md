# Veletapp

[English](README.en.md)

Un solo programa para el teclado, el ratón y los auriculares, en lugar de uno por marca. Nació para el Mountain Everest Max, cuyo fabricante dejó de mantener el suyo, y hoy también maneja aparatos de Logitech y Corsair.

![Portada de Veletapp](docs/inicio.jpg)

## Qué hace

- **Luces de la habitación** (Philips Hue, Yeelight, Govee) que saben dónde están respecto al monitor. Las tiras LED se colocan sobre un dibujo de la pantalla y, si el modelo lo permite, cada tramo lleva su color.
- **Corrige cada auricular según su modelo:** miles de ellos, con las mediciones del proyecto [AutoEq](https://github.com/jaakkopasanen/AutoEq) (MIT).
- **Avisa de firmware nuevo** en Logitech, según sus notas oficiales; en Corsair muestra tu versión y abre su herramienta oficial. Veletapp nunca instala firmware.
- **Perfiles por tipo de juego** con un clic, y otros desde un enlace.
- **Luces que siguen la pantalla** en cualquier juego, y otros doce efectos.
- **Teclas a tu gusto:** abrir programas, atajos, macros, textos, OBS, Discord o Spotify, con una función al pulsar y otra al mantener.
- **Sensibilidad y frecuencia del ratón**, con niveles y un ajuste distinto para cada juego.
- **Ecualizador que cambia solo según el juego**, en cualquier auricular. Usa [Equalizer APO](https://sourceforge.net/projects/equalizerapo/).
- **Todas las baterías en un sitio**, también las de aparatos Bluetooth y mandos, con icono junto al reloj.
- **Plugin para Stream Deck.**

No pide cuenta, no envía datos tuyos y no necesita permisos de administrador. Una vez al día consulta las páginas de Logitech y Corsair por si hay firmware nuevo, y descarga de AutoEq la medición de tus auriculares. Se apaga en Ajustes, «Consultar internet».

La ventana está en español e inglés y elige el idioma de Windows. Para añadir otro, traduce [`Idiomas/en.txt`](Idiomas/en.txt): es un archivo de texto y no hace falta programar.

## Instalar

1. Descarga `Veletapp.zip` de la última versión publicada y descomprímelo en una carpeta tuya.
2. Cierra el programa del fabricante: dos a la vez se pelean por el mismo aparato.
3. Abre `Veletapp.exe`.

El programa no está firmado, así que Windows puede avisar la primera vez. Para no fiarte a ciegas, cada versión se compila en público en la pestaña Actions y lleva su huella SHA-256.

Necesita Windows 10 u 11 de 64 bits. Los ajustes se guardan en la carpeta `datos`, junto al programa.

## Qué se ha probado

| Aparato | Estado |
| --- | --- |
| Mountain Everest Max (distribución española) | Probado a diario |
| Logitech PRO X 2 con receptor Lightspeed | Probado a diario |
| Corsair Virtuoso RGB Wireless | Probado a diario |
| Batería de aparatos Bluetooth | Probado con auriculares y mando Xbox |
| Otros ratones, teclados y auriculares Logitech con HID++ 2.0 | Programado, sin probar |
| Otros ratones y teclados Corsair, HS80, HS70 y Void | Programado, sin probar |
| Mandos de PlayStation y Switch | Programado, sin probar |

Si tienes uno de los que faltan, [cuéntanos cómo te va](../../issues/new/choose). El informe que pide se copia desde Ajustes y no lleva datos personales.

## Límites

- Mientras Veletapp lleva las luces de un aparato Corsair, alguna tecla especial puede no responder. Por eso viene apagado.
- El teclado se dibuja con la distribución española.
- Veletapp no actualiza el firmware de nada.

## Compilar

Con el [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) en Windows:

```
dotnet publish Veletapp.csproj -c Release -o app
dotnet run --project tests/tests.csproj
```

## Agradecimientos y licencia

Los protocolos se conocen gracias a [K2](https://github.com/FrankieDedo/k2) y a los proyectos de Base Camp para Linux (Mountain), [Solaar](https://github.com/pwr-Solaar/Solaar) (Logitech), [OpenLinkHub](https://github.com/jurkovic-nikola/OpenLinkHub) (Corsair), [HeadsetControl](https://github.com/Sapd/HeadsetControl) (auriculares) y [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) (tiras Govee).

Licencia [GPL 3.0](LICENSE). Proyecto independiente, sin relación con Mountain, Logitech, Corsair, Elgato ni las demás marcas citadas, que son de sus dueños. Úsalo bajo tu responsabilidad.
