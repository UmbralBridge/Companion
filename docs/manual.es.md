# UmbralBridge 1.0.0 · Manual de usuario

[English](manual.md) · [Companion para Windows](https://github.com/UmbralBridge/Companion/releases) · [Integración para Home Assistant](https://github.com/UmbralBridge/Integration/releases)

**Elige qué quieres vincular.** Si solo necesitas saber si el PC está encendido, puedes terminar después del paso 2. Cada usuario de Windows decide por separado si quiere compartir su sesión personal.

| Objetivo | Dónde empezar | Resultado en la tarjeta |
| --- | --- | --- |
| Consultar energía y tiempo de actividad antes de iniciar sesión | Instalador de Windows, paso 2 | **Equipo físico** |
| Consultar actividad, controlar la reproducción y bloquear Windows | Companion, paso 3 | **Mi sesión** |
| Ambas funciones | Completa las dos vinculaciones con códigos distintos | Dos estados independientes |

Las imágenes muestran la interfaz en inglés, un equipo simulado y un perfil de prueba. La dirección del campo vacío es un ejemplo. Usa la dirección HTTPS de tu propio servidor de confianza.

## 1. Añadir la tarjeta

Necesitas Home Assistant 2026.6 o posterior y un PC con Windows x64. Haz una copia de seguridad de Home Assistant antes de instalar.

1. En HACS, abre **Repositorios personalizados** y añade `https://github.com/UmbralBridge/Integration` como **Integración**. Descarga UmbralBridge 1.0.0 y reinicia Home Assistant.
2. En **Ajustes → Dispositivos y servicios**, añade **UmbralBridge** si aún no está configurado. Recarga el panel.
3. Edita el panel, elige **Añadir tarjeta → Por tarjeta**, busca **UmbralBridge**, selecciona **UmbralBridge · PC privados** y guarda. Si prefieres la opción manual, usa este YAML.

```yaml
type: custom:umbral-bridge-card
```

La integración registra la tarjeta automáticamente. Si solo ves entidades de actualización, cambia a **Por tarjeta**. Si la tarjeta no aparece, recarga el navegador después del reinicio.

![Tarjeta de ejemplo con Administración desplegada y un equipo conectado](images/private-pcs.png)

*La imagen muestra el resultado del paso 2. Al principio la tarjeta estará vacía.*

## 2. Vincular el equipo físico

1. Ejecuta **UmbralBridge-Setup-1.0.0.exe** como administrador. Conserva la ruta predeterminada en Archivos de programa. En una instalación nueva, el servicio de energía viene marcado.
2. Espera a que Windows muestre **Vincular equipo físico**. Entra como administrador de Home Assistant y abre **PC privados → Administración → Vincular equipo físico** (*Pair physical PC*). Pulsa **Copiar para el instalador**.
3. Pega los datos en el primer campo de Windows. Comprueba la dirección HTTPS y confirma antes de dos minutos. Si no puedes copiar, introduce por separado el código del equipo y la dirección. Finaliza la instalación.
4. Comprueba que **Equipo físico** figure como **Conectado**. Windows instala e inicia el servicio al completar la vinculación. Si omitiste ese paso, vuelve a ejecutar el instalador y selecciona el servicio de energía.

En este punto es normal ver **Sesión personal desconectada**. El servicio del equipo funciona de forma independiente. El inicio rápido de Windows puede conservar el tiempo de actividad después de apagar. **Último cambio** indica cuándo Home Assistant observó el cambio de estado.

## 3. Conectar una sesión personal

![Pantalla de conexión con el nuevo aviso de sesión personal y los campos vacíos](images/connection.png)

1. Entra en Home Assistant con tu propia cuenta y pulsa **Vincular mi sesión** (*Pair my session*) en la tarjeta.
2. En **Companion → Conexión**, introduce la dirección HTTPS de Home Assistant y el nuevo código personal antes de dos minutos. No compartas el código ni uses uno generado por otra persona.
3. Revisa **Preferencias** y las reglas locales de privacidad. El propietario puede ver los títulos autorizados y conceder acceso a terceros. Marca **Recordar y reconectar al iniciar** si quieres conservar la vinculación. Pulsa **Conectar**.
4. Comprueba **Mi sesión**. Cerrar la ventana deja Companion en la bandeja. Para finalizar la sesión de escritorio, usa **Salir**. El servicio del equipo sigue funcionando.

## 4. Controlar la reproducción con VLC

![Adaptador oficial de VLC activado sin credenciales de usuario](images/vlc.png)

1. Si quieres controlar VLC, configura manualmente su interfaz HTTP para que escuche solo en el propio PC (`127.0.0.1`) con contraseña. Abre VLC. Asigna un puerto local diferente a cada instancia.
2. En **Adaptadores → VLC**, activa el adaptador para esta sesión. Elige un alias e introduce el puerto y la contraseña HTTP de VLC. Desplázate hacia abajo si hace falta. Marca **Permitir pausa y reanudación** para controlar el reproductor o déjalo desmarcado para solo lectura. Pulsa **Conectar VLC**.
3. Puedes conectar hasta cuatro instancias. En **Mi sesión**, elige el reproductor o deja la selección automática. **Reanudar grupo** solo reanuda las sesiones compatibles pausadas por el grupo. Vuelve a conectar el adaptador después de reiniciar VLC o salir de Companion.

Si el puerto está cerrado, comprueba que VLC esté abierto y escuche en ese puerto. Si rechaza las credenciales, revisa la contraseña HTTP de VLC. No hace falta instalar extensiones ni cambiar el reproductor predeterminado.

## 5. Actualizar o retirar acceso

- **Desde la RC.1**. Actualiza Integration en HACS y reinicia Home Assistant. Instala Companion sobre la copia actual. Deja desmarcadas la instalación limpia y la sustitución de la vinculación. Comprueba los dos estados antes de generar un código nuevo.
- **Desde la beta.5 o anterior**. Descarga el instalador de Windows manualmente. Conserva la configuración de UmbralBridge. Las credenciales antiguas de HASS.Agent requieren una nueva vinculación.
- **Para eliminar un equipo**. Verifica el nombre antes de abrir su engranaje y elegir **Detalles de conexión → Desvincular**. Esto revoca los permisos de esa entrada. Si corresponde, desvincula también la sesión personal por separado. Revisa las automatizaciones que usen los identificadores anteriores.
