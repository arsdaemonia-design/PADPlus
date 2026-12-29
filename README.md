<p align="center"><img src="icons/logo.png" width="180" alt="PAD+"></p>

# PAD+

[![Descargas](https://img.shields.io/github/downloads/arsdaemonia-design/PADPlus/total?label=descargas&color=d847ee&labelColor=0b0f17)](https://github.com/arsdaemonia-design/PADPlus/releases)

**[Ver el sitio y probarlo](https://arsdaemonia-design.github.io/PADPlus/)** · **[Descargar](https://github.com/arsdaemonia-design/PADPlus/releases/latest)** · [English](#english)

Usa casi cualquier mando en Windows: de Switch y Switch 2, de PlayStation, estilo GameCube y USB genéricos (DirectInput). PAD+ los convierte en uno de Xbox 360 que los juegos entienden y te deja mapear cada botón. Los de Switch también pueden salir como DualShock 4. Para Windows 10 y 11 de 64 bits.

![El mapeador de botones de PAD+](docs/img/portada.jpg)

## Cuál descargar

| Archivo | Tamaño | Para quién |
|---|---|---|
| `…-win-x64-standalone.zip` | 92 MB | **Si tienes dudas, este.** Trae .NET 8 y los instaladores de los controladores. |
| `…-win-x64-portable.zip` | 21 MB | Si ya tienes .NET 8 Desktop Runtime, o lo instalas con `Instalar_Dependencias.bat`. |

Los dos llevan el mismo programa.

## Instalar

1. Descomprime el ZIP y abre `PAD+.exe`. Si Windows dice «editor desconocido», es porque no tiene firma digital.
2. Haz clic en **ViGEm: Instalar**, arriba. [ViGEmBus](https://github.com/nefarius/ViGEmBus) es obligatorio: crea el mando virtual. [HidHide](https://github.com/nefarius/HidHide) es opcional y evita que el juego reciba cada pulsación dos veces.
3. Conecta el mando:
   - **Switch por USB:** aparece solo.
   - **Switch por Bluetooth:** mantén pulsado el botón redondo de sincronizar hasta que corran las luces y pulsa **Vincular BT**.
   - **DirectInput por USB:** añádelo una vez en **Mandos 3rd** ([cómo](#mandos-compatibles)).

## Qué hace

- **Convierte** mandos de Switch y DirectInput en uno virtual de Xbox 360, y puede esconder el original con HidHide.
- **Mapeo:** cambia cualquier botón por otro, una tecla o un clic, en un mando dibujado en pantalla. Invierte A/B y X/Y con una casilla.
- **Test y drift:** prueba sticks, botones, gatillos y giroscopio en vivo, y ajusta la zona muerta de cada stick.
- **Un perfil por mando**, con hasta cuatro conectados a la vez.
- **Joy-Con:** se unen solos al conectarse, o se usan por separado.
- **Giroscopio** como ratón o como stick, y vibración, en los mandos de Switch que los tienen.
- **Batería y número de jugador** en cada mando.
- **Arranque con Windows** en la bandeja, y aviso de versiones nuevas.

La interfaz está en español.

## Mandos compatibles

| Tipo | Mandos |
|---|---|
| Switch | Joy-Con, Pro Controller, SNES, Nintendo 64 y SEGA Genesis |
| Switch 2 | Joy-Con, Pro Controller (con GL, GR y Chat) y GameCube |
| DirectInput | PlayStation (DualShock 4), Fight Pad y Battle Pad estilo GameCube, adaptadores y mandos USB genéricos. Salen como Xbox 360 |

Los DirectInput se añaden a mano, una sola vez: abre **Mandos 3rd**, elige el tuyo, pulsa **Agregar a PAD+**, márcalo como **Mando DirectInput Genérico** y pulsa **Guardar y Aplicar**. PAD+ espera el orden de botones habitual: si alguno sale cambiado, corrígelo en **Mapeo**.

## Si algo falla

- **El juego recibe cada botón dos veces:** instala HidHide y reinicia PAD+.
- **PAD+ no crea el mando de Xbox:** arriba debe decir **ViGEm: Activo**. Si no, instala ViGEmBus y reinicia.
- **El stick se mueve solo:** sube su zona muerta en la pestaña **Test** y guárdala en el perfil.
- **Otra cosa:** [cuéntalo aquí](https://github.com/arsdaemonia-design/PADPlus/issues) con el modelo de tu mando y si va por USB o Bluetooth.

## Compilar

Con el [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0):

```powershell
git clone https://github.com/arsdaemonia-design/PADPlus.git
cd PADPlus
dotnet build PADPlus.sln -c Release
```

`build_release.ps1 -IncludeStandalone` genera los dos ZIP. Al subir un tag `vX.Y.Z`, GitHub Actions publica la release.

## Créditos

- [BetterJoy](https://github.com/Davidobot/BetterJoy), de Davidobot: el código del que nació PAD+.
- [ViGEmBus](https://github.com/nefarius/ViGEmBus) y [HidHide](https://github.com/nefarius/HidHide), de Nefarius.
- [dekuNukem](https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering) y [Nadeflore](https://github.com/Nadeflore): documentación de los mandos de Switch y Switch 2.
- [rajkosto](https://github.com/rajkosto): protocolo UDP de movimiento.
- [JoyconLib](https://github.com/Looking-Glass/JoyconLib), de Looking-Glass, y [JoyCon-Driver](https://github.com/mfosse/JoyCon-Driver), de mfosse.

## Apoya a Skaso

Si te gusta lo que hago, puedes invitarme un café. Es un apoyo voluntario a mi trabajo como creador: todo seguirá siendo gratis y no se paga por juegos, ports ni mods.

**[Invítame un café en Ko-fi](https://ko-fi.com/I8J82DBPFP)**

## Licencia

[MIT](LICENSE). PAD+ no tiene relación con Nintendo, Microsoft ni Sony.

---

## English

**[Website and live demo](https://arsdaemonia-design.github.io/PADPlus/)** · **[Download](https://github.com/arsdaemonia-design/PADPlus/releases/latest)** (the app is in Spanish)

Use almost any controller on Windows: Switch and Switch 2, PlayStation, GameCube-style and generic USB (DirectInput). PAD+ converts them into an Xbox 360 one that games understand, and lets you remap every button. Switch ones can also show up as a DualShock 4. For 64-bit Windows 10 and 11.

**Which file?** `standalone` (92 MB) includes .NET 8 and the driver installers: pick it if in doubt. `portable` (21 MB) needs the .NET 8 Desktop Runtime, which `Instalar_Dependencias.bat` can install. Both contain the same program.

**Install**

1. Unzip and open `PAD+.exe`. Windows may say “unknown publisher” because it is not digitally signed.
2. Click **ViGEm: Instalar** at the top. ViGEmBus is required: it creates the virtual controller. HidHide is optional and stops games from getting every press twice.
3. Connect the controller. A Switch one shows up by itself over USB. Over Bluetooth, hold the round sync button until the lights run and press **Vincular BT**. Add a DirectInput one once: in **Mandos 3rd**, pick it, press **Agregar a PAD+**, mark it as **Mando DirectInput Genérico** and press **Guardar y Aplicar**.

**What it does**

- Remap any button to another one, a key or a click (**Mapeo** tab), and swap A/B and X/Y.
- Test sticks, buttons, triggers and gyro live, and set each stick's dead zone to stop drift (**Test** tab).
- One profile per controller, with up to four connected.
- Joy-Con join by themselves, or work separately.
- Gyro as mouse or stick and rumble on the Switch controllers that have them, plus battery and player number.

**Controllers:** Joy-Con, Pro Controller, SNES, Nintendo 64 and SEGA Genesis for Switch; Joy-Con, Pro Controller and GameCube for Switch 2; and over DirectInput, PlayStation (DualShock 4), GameCube-style Fight Pads and Battle Pads, adapters and generic USB controllers, which show up as Xbox 360.

[Report a problem](https://github.com/arsdaemonia-design/PADPlus/issues) · [MIT license](LICENSE) · Based on [BetterJoy](https://github.com/Davidobot/BetterJoy) by Davidobot

**Support Skaso:** If you like what I do, you can buy me a coffee. It is a voluntary way to support my work as a creator: everything stays free, and you are not paying for games, ports or mods. [Ko-fi](https://ko-fi.com/I8J82DBPFP)
