# Publicación en la tienda de Microsoft

DotnetDeployer (1.0.83 o posterior) genera el paquete MSIX para la tienda y envía las
actualizaciones. Microsoft exige que la primera versión se suba a mano.

## 1. Reservar la aplicación

1. Crear la cuenta de desarrollador individual (gratuita) en <https://storedeveloper.microsoft.com>.
2. En Partner Center, reservar el nombre de la aplicación. El nombre que muestra el paquete es
   `Product` en `EvaluacionesApp.Desktop.csproj` (ahora `Evaluaciones`) y debe coincidir con un
   nombre reservado. Si no está libre, hay que cambiar `Product`.
3. Copiar de la página de identidad del producto a `msix` en `deployer.yaml`:

| Partner Center | `deployer.yaml` |
|----------------|-----------------|
| Package/Identity/Name | `identityName` |
| Package/Identity/Publisher | `publisher` |
| Package/Properties/PublisherDisplayName | `publisherDisplayName` |

`languages: [es-ES]` declara el paquete en español. Necesita una versión de DotnetDeployer
posterior a la 1.0.83, que lo ignora y lo declara en inglés.

## 2. Subir la primera versión a mano

```bash
dotnetdeployer --package-only \
  --package-project EvaluacionesApp.Desktop/EvaluacionesApp.Desktop.csproj \
  --package-target msix:x64 \
  --output-dir artifacts
```

Subir el archivo `-store.msix` a Partner Center y completar la ficha: descripción, capturas,
clasificación por edades y dirección de la política de privacidad, que es obligatoria para
aplicaciones de escritorio. Hay un texto en [privacidad.md](privacidad.md).

El paquete pide `runFullTrust`, como toda aplicación de escritorio en MSIX. Si Partner Center
pide un motivo: es una aplicación de escritorio Avalonia que se ejecuta con los permisos del usuario.

## 3. Activar el envío automático

Cuando la primera versión esté publicada:

1. En Partner Center, *Account settings > User management > Microsoft Entra applications*,
   añadir una aplicación con el rol *Manager (Windows)* y crear una clave.
2. Definir estas variables donde se ejecuta DotnetDeployer:
   `MICROSOFT_STORE_TENANT_ID`, `MICROSOFT_STORE_CLIENT_ID` y `MICROSOFT_STORE_CLIENT_SECRET`.
3. Cambiar `microsoftStore.enabled` a `true` en `deployer.yaml`.
4. Comprobarlo con `dotnetdeployer --dry-run`, que no envía nada.

Desde entonces, cada despliegue envía la versión nueva a certificación.

## Versiones

La tienda no admite versiones anteriores a la 1.0.0, así que `GitVersion.yml` fija
`next-version: 1.0.0`. Las siguientes se calculan a partir de las etiquetas, como hasta ahora.

## Datos del usuario

En la versión de la tienda, Windows guarda los archivos nuevos de `AppData` en una carpeta privada
del paquete y los borra al desinstalar la aplicación. Si ya había datos de la versión instalada con
el `.exe`, los abre desde su ubicación original. Conviene avisar en la ficha de que antes
de desinstalar hay que guardar una copia desde la sección Copias.
