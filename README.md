# PitBanner

**English:** OBS overlay for iRacing. On track it shows your position, gaps and lap times; off track, your channel banner.
Open `PitBanner.exe` and keep it running, set it up at http://localhost:8770/config, then add a 1920 x 141 Browser source
in OBS with `http://localhost:8770`. Needs 64-bit Windows 10 or 11, with iRacing and OBS on the same PC.
You can change the language in the settings. Not affiliated with iRacing.

---

Barra para OBS: en pista muestra los tiempos de iRacing y, fuera de pista, el banner del canal.

## Usarlo
1. Arranca el programa (`PitBanner.exe`, o `dotnet run` con el SDK de .NET 8 o posterior) y déjalo abierto.
2. Abre http://localhost:8770/config y pon tu nombre, mensajes, logo, colores y los datos que quieres ver.
3. En OBS: Fuentes > + > Navegador, URL `http://localhost:8770`, ancho 1920, alto 141.

Puedes subir un audio entero y elegir el trozo (hasta 10 segundos) en la propia página.
Suena al ganar o perder posición, al chocar o hacer un trompo, al salirte de la pista (apagado de serie), al mejorar tu vuelta y al cruzar la meta.
Los sonidos salen de esa misma fuente de navegador. Para tenerlos en el mezclador de OBS
con su propio volumen, marca "Controlar audio a través de OBS" en las propiedades de la fuente.

Los cambios que guardes salen en OBS al momento. Si el hueco es más estrecho, baja el ancho de la fuente
y pon de alto el 7,3 % del ancho (1400 x 103, por ejemplo).

Para colocarla sin abrir iRacing: `http://localhost:8770/?demo` (tiempos) y `http://localhost:8770/?banner` (banner).

La configuración se guarda en `%APPDATA%\PitBanner`, así que actualizar el programa no la borra.

## Sacar el .exe para otros streamers
Haz doble clic en `crear-exe.bat`. Necesita internet la primera vez. El resultado es `dist\PitBanner.exe`:
un solo archivo que funciona sin instalar .NET. Sale sin configurar y la primera vez abre la página de configuración.

## Publicar una versión nueva
1. Pon tu repositorio en `Repo`, al principio de `Program.cs` (solo la primera vez).
2. Sube el número en `<Version>`, dentro de `PitBanner.csproj`.
3. Genera el .exe con `crear-exe.bat`.
4. Crea una Release en GitHub con la etiqueta `v` + ese número (por ejemplo `v1.2.0`) y adjunta `PitBanner.exe`.

Quien tenga una versión anterior verá el aviso al abrir la página de configuración. No se actualiza solo.

Creado por Gabriel Llaves Quiñones (llavesquisw)
