# Joystick a Teclado

Aplicación sencilla para Windows 10 y Windows 11. Permite elegir una tecla del teclado visual, pulsar el botón del mando que se desea asociar y guardar la configuración.

## Uso
1. Abre **JoystickATeclado.exe**.
2. Conecta el control USB.
3. Selecciona una tecla en el teclado que aparece.
4. Pulsa **ASIGNAR BOTÓN DEL JOYSTICK** y después el botón o dirección del mando.
5. Pulsa **GUARDAR**.

La configuración se almacena en `%AppData%\JoystickTeclado\config.json`.

## Compatibilidad
- Windows 10 y Windows 11.
- Controles Xbox compatibles con XInput.
- Joysticks que Windows expone mediante la API multimedia WinMM (botones, POV y ejes X/Y).
- Publicaciones independientes para Windows x64 y x86; no requiere instalar .NET en el equipo destino.

## Limitación de la primera versión
Algunos mandos genéricos modernos solo exponen sus controles mediante DirectInput/HID y podrían no aparecer mediante WinMM. Se debe probar con los modelos de mando que se usarán en el evento antes de dar por terminada la compatibilidad. La aplicación tampoco puede enviar teclas a ventanas que se ejecutan como administrador si ella misma no tiene el mismo nivel de permisos.

## Compilar
```powershell
dotnet publish src/JoystickTeclado/JoystickTeclado.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/win-x64
```
