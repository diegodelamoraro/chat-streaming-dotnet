# Spec Delta

## Purpose

Permite que cada persona tenga una cuenta propia en ChatStream, inicie sesión de forma segura y acceda solo a sus propios datos.

## ADDED Requirements

### Requirement: Registro de usuario
El sistema SHALL permitir crear una cuenta con email y contraseña. El email MUST ser único (sin distinguir mayúsculas) y la contraseña MUST tener al menos 8 caracteres, con al menos una letra y un número.

#### Scenario: Registro correcto
- **WHEN** un visitante se registra con un email no usado y una contraseña válida
- **THEN** el sistema crea la cuenta y responde con éxito sin devolver la contraseña

#### Scenario: Email ya registrado
- **WHEN** un visitante se registra con un email que ya existe, aunque cambien las mayúsculas
- **THEN** el sistema rechaza el registro con un error de validación y no crea una segunda cuenta

#### Scenario: Contraseña débil
- **WHEN** un visitante se registra con una contraseña de menos de 8 caracteres o sin números
- **THEN** el sistema rechaza el registro indicando qué regla no se cumple

### Requirement: Inicio de sesión
El sistema SHALL emitir un token de acceso de corta duración y un token de renovación cuando el usuario presenta credenciales válidas.

#### Scenario: Credenciales válidas
- **WHEN** un usuario inicia sesión con su email y contraseña correctos
- **THEN** el sistema devuelve un token de acceso, su caducidad y un token de renovación

#### Scenario: Credenciales inválidas
- **WHEN** alguien inicia sesión con un email inexistente o una contraseña incorrecta
- **THEN** el sistema responde 401 con el mismo mensaje genérico en ambos casos, sin revelar si el email existe

### Requirement: Renovación de sesión
El sistema SHALL permitir obtener un nuevo token de acceso presentando un token de renovación válido, sin volver a pedir la contraseña.

#### Scenario: Renovación correcta
- **WHEN** el cliente presenta un token de renovación válido y no caducado
- **THEN** el sistema devuelve un nuevo token de acceso

#### Scenario: Token de renovación inválido
- **WHEN** el cliente presenta un token de renovación caducado o manipulado
- **THEN** el sistema responde 401 y el cliente debe volver a iniciar sesión

### Requirement: Protección de endpoints
Todos los endpoints de conversaciones, mensajes, modelos y consumo SHALL requerir un token de acceso válido.

#### Scenario: Petición sin token
- **WHEN** una petición llega a un endpoint protegido sin token o con un token caducado
- **THEN** el sistema responde 401 y no ejecuta la operación

### Requirement: Limitación de intentos de inicio de sesión
El sistema SHALL bloquear temporalmente una cuenta tras 5 intentos fallidos consecutivos de inicio de sesión.

#### Scenario: Demasiados intentos fallidos
- **WHEN** se producen 5 intentos fallidos seguidos para la misma cuenta
- **THEN** los siguientes intentos se rechazan durante 5 minutos, aunque la contraseña sea correcta

### Requirement: Cierre de sesión en el cliente
El frontend SHALL permitir cerrar sesión, eliminando los tokens almacenados y volviendo a la pantalla de inicio de sesión.

#### Scenario: Usuario cierra sesión
- **WHEN** el usuario pulsa "Cerrar sesión"
- **THEN** el cliente borra sus tokens y muestra la pantalla de inicio de sesión
