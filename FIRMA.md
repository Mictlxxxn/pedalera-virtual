# Firma de código de Mictlxn Guitar Amp

Windows confía más en los programas firmados con un certificado de código. Sin firma, Smart App Control y
SmartScreen pueden bloquear el instalador en PCs nuevas o de empresa. Este documento explica las rutas
posibles y cómo activar la firma en el pipeline. **El pipeline ya está preparado**: en cuanto existan los
secretos correspondientes en el repositorio, cada release sale firmada sin tocar nada más.

## Qué ruta te conviene

| Ruta | Para quién | Costo aprox. | Tiempo de alta | Integración |
|---|---|---|---|---|
| **A. Azure Artifact Signing** (antes Trusted Signing) | Personas físicas **solo en EE. UU. y Canadá**; empresas en EE. UU., Canadá, UE, Reino Unido, Australia, NZ, Japón, Corea, Singapur, Suiza, Noruega e Israel | ≈ 10 USD/mes | 1 a 30 días hábiles de validación de identidad | Automática en GitHub Actions (ya lista) |
| **B. Certificado OV de una autoridad certificadora** (Certum, Sectigo, SSL.com, GlobalSign) | Cualquier país, personas o empresas | Certum: ≈ 70–100 EUR el primer año con tarjeta y lector; otras CA: 200–400 USD/año | Días (verificación de identidad) | La clave vive en una tarjeta o token USB, así que se firma **en local** con `publicar.ps1 -Local -FirmaParams ...` |
| **C. SignPath Foundation** | Proyectos de código abierto con licencia OSS | Gratis | Semanas (revisión manual del proyecto) | Su propia acción de GitHub; requiere publicar el código bajo licencia MIT u otra OSS |
| **D. Sin firma** | Uso personal | Gratis | Inmediato | En la PC personal: Seguridad de Windows > Control de aplicaciones y navegador > desactivar Smart App Control |

Si no vives en EE. UU. o Canadá y no tienes empresa en los países de la lista, la ruta A no está disponible.
La ruta realista es la **B** (un certificado individual de Certum es la más económica) o la **C** si aceptas
publicar el código como software libre.

## Ruta A: Azure Artifact Signing

1. En el portal de Azure, registra el proveedor `Microsoft.CodeSigning` y crea un recurso **Artifact Signing
   account** (SKU Basic). Anota el **endpoint** regional, por ejemplo `https://eus.codesigning.azure.net`.
2. Completa la **validación de identidad** (Individual o Organización). Para individual se usa la app
   Microsoft Authenticator con pasaporte, licencia o identificación oficial.
3. Crea un **certificate profile** de tipo *Public Trust*.
4. En Microsoft Entra ID crea un **registro de aplicación** (service principal) con un secreto de cliente, y
   asígnale el rol **Artifact Signing Certificate Profile Signer** sobre la cuenta de firma.
5. Guarda los secretos en el repositorio (desde esta carpeta, con GitHub CLI):

```powershell
gh secret set SIGNING_ENDPOINT --body "https://eus.codesigning.azure.net"
```
```powershell
gh secret set SIGNING_ACCOUNT --body "nombre-de-tu-cuenta"
```
```powershell
gh secret set SIGNING_PROFILE --body "nombre-del-perfil"
```
```powershell
gh secret set AZURE_TENANT_ID --body "..."
```
```powershell
gh secret set AZURE_CLIENT_ID --body "..."
```
```powershell
gh secret set AZURE_CLIENT_SECRET --body "..."
```

6. Ensaya sin publicar: en GitHub > Actions > "Compilar y publicar" > *Run workflow* con la casilla
   **empaquetar** marcada. El paso "Comprobar firma del instalador" debe decir `Valid`.
7. Publica normalmente con `.\publicar.ps1 -Version X.Y.Z -Notas "..."`.

## Ruta B: certificado de una autoridad certificadora

Desde 2023 las claves de los certificados de código deben vivir en hardware (tarjeta o token USB) o en la
nube de la CA, así que normalmente **no** se obtiene un archivo .pfx. Se firma en la PC que tiene el token:

1. Compra el certificado (por ejemplo *Certum Code Signing* para individuos, con su tarjeta y lector) y
   completa la verificación de identidad.
2. Instala el software del token y comprueba que el certificado aparece en `certmgr.msc` > Personal.
3. Publica en local, pasando los parámetros de `signtool` (sin la palabra `sign`):

```powershell
.\publicar.ps1 -Version 1.2.0 -Local -Subir -Notas "..." -FirmaParams '/n "Tu Nombre" /tr http://time.certum.pl /td sha256 /fd sha256'
```

`/n` es el nombre del sujeto del certificado tal como aparece en certmgr. El token pedirá el PIN una vez.

Si tu CA sí te entregó un .pfx (poco habitual hoy), puedes firmar en la nube guardándolo como secreto:

```powershell
gh secret set SIGNING_PFX_BASE64 --body ([Convert]::ToBase64String([IO.File]::ReadAllBytes("C:\ruta\certificado.pfx")))
```
```powershell
gh secret set SIGNING_PFX_PASSWORD --body "contraseña-del-pfx"
```

## Ruta C: SignPath Foundation

Requiere una licencia de código abierto en el repositorio (por ejemplo MIT) y solicitar el alta en
signpath.org/foundation. Tras la aprobación, SignPath entrega una integración propia para GitHub Actions
que firma los artefactos de cada build. Si eliges esta ruta, hay que añadir el archivo `LICENSE` y adaptar
el workflow; es un cambio pequeño una vez aprobado el proyecto.

## Cómo saber si una release quedó firmada

En el log del workflow, el paso **Comprobar firma del instalador** muestra `Estado de firma: Valid` y el
nombre del firmante. También puedes comprobarlo en cualquier PC con:

```powershell
Get-AuthenticodeSignature .\PedaleraVirtual-win-Setup.exe | Format-List Status, SignerCertificate
```
