# Crossplay · Notas para modificar el proyecto

## Desarrollo

Probado en Windows 11 de 64 bits, Steam build 27350014, Unity 6000.3.26f1 con Mono y [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). El complemento usa Harmony y UI Toolkit. El proceso de captura usa [Windows Graphics Capture para una ventana](https://learn.microsoft.com/en-us/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow) y Direct3D 11. El juego conserva sus ensamblados originales.

Para compilar se necesita la instalación local del juego, Visual Studio Build Tools con MSBuild, Roslyn, C++ x64 y Windows SDK. `Build.ps1` obtiene la versión indicada de BepInEx y valida el SHA-256 del ZIP si falta la dependencia. Los binarios quedan en `dist\Crossplay`.

```powershell
.\Build.ps1
.\tests\TestManaged.ps1
.\Instalar.ps1
```

La prueba abre y tapa una ventana sintética de colores, comprueba los fotogramas recibidos y confirma el cierre del capturador. No necesita abrir el juego ni capturar ventanas personales.

## Distribución

Ejecuta .\Empaquetar.ps1 después de compilar. Envía únicamente Crossplay-Jugadores.zip. El ZIP de la versión 1.0.0 incluye también el código fuente y las pruebas.

## Crossplay 2.0

El capturador usa audio de proceso de Windows y entrega PCM mono a 48 kHz. La prueba genera un tono suave y comprueba la parada y el reinicio. El juego negocia una pista de audio adicional por conexión WebRTC. Cada receptor coloca un AudioSource en DisplayWorldPosition con atenuación lineal de 1 a 9 unidades.

Para validar con dos equipos, comprueba el monitor en privado, emite un vídeo de prueba y revisa encuadre, sincronización y volumen de cerca y de lejos. Prueba F7 y F8, deja de compartir y verifica que se corta la señal. Repite al cambiar de pestaña, salir del PC y reconectar.
En la beta 2 (versión interna 2.0.1), ejecuta .\tests\TestLanguage.ps1 después de compilar para comprobar la selección inicial, el cambio de idioma y la persistencia de la preferencia.
