# Spec Delta

## Purpose

Permite enviar un mensaje en una conversación y recibir la respuesta del modelo de IA de forma progresiva, a medida que se genera, con control de cancelación y errores.

## ADDED Requirements

### Requirement: Enviar mensaje
El sistema SHALL aceptar un mensaje de texto del usuario en una de sus conversaciones. El texto MUST tener entre 1 y 8 000 caracteres tras eliminar espacios en los extremos.

#### Scenario: Mensaje válido
- **WHEN** el usuario envía un mensaje válido a una de sus conversaciones
- **THEN** el sistema guarda el mensaje del usuario y comienza a generar la respuesta

#### Scenario: Mensaje vacío o demasiado largo
- **WHEN** el usuario envía un mensaje vacío o de más de 8 000 caracteres
- **THEN** el sistema lo rechaza con un error de validación, sin llamar al modelo ni guardar nada

### Requirement: Contexto de la conversación
Para generar cada respuesta, el sistema SHALL enviar al modelo las instrucciones del sistema y los mensajes anteriores de la conversación, de modo que el asistente tenga en cuenta lo ya hablado.

#### Scenario: Pregunta de seguimiento
- **WHEN** el usuario dice "Me llamo Ana" y en el siguiente mensaje pregunta "¿Cómo me llamo?"
- **THEN** la respuesta del asistente puede usar el nombre dado en el mensaje anterior

### Requirement: Respuesta en streaming
El sistema SHALL entregar la respuesta como un flujo de Server-Sent Events: fragmentos de texto en orden según se generan, seguidos de un único evento final con el id del mensaje guardado y el consumo de tokens.

#### Scenario: Respuesta progresiva
- **WHEN** el modelo genera una respuesta
- **THEN** el cliente recibe fragmentos de texto antes de que termine la generación completa

#### Scenario: Evento final
- **WHEN** termina la generación
- **THEN** el cliente recibe un evento final con el id del mensaje del asistente, los tokens de entrada y salida y el coste estimado, y el flujo se cierra

### Requirement: Visualización progresiva en la interfaz
El frontend SHALL mostrar el texto de la respuesta a medida que llegan los fragmentos, con un indicador de "generando" mientras el flujo esté abierto.

#### Scenario: Usuario espera la respuesta
- **WHEN** llegan fragmentos de la respuesta
- **THEN** la interfaz los añade al mensaje del asistente en pantalla sin esperar al final

### Requirement: Un solo envío en curso por conversación
El sistema SHALL rechazar un nuevo mensaje en una conversación mientras haya una respuesta generándose en esa misma conversación.

#### Scenario: Envío simultáneo
- **WHEN** el usuario envía un mensaje en una conversación cuya respuesta anterior aún se está generando
- **THEN** el sistema responde 409 y no inicia una segunda generación

### Requirement: Cancelación de la generación
El usuario SHALL poder detener una respuesta en curso. Al cancelar, el sistema MUST dejar de pedir texto al modelo y guardar la respuesta parcial marcada como "cancelada".

#### Scenario: Usuario pulsa "Detener"
- **WHEN** el usuario detiene una respuesta mientras se está generando
- **THEN** el flujo se cierra, la generación se detiene y el mensaje del asistente queda guardado con el texto parcial y el estado "cancelado"

#### Scenario: El cliente se desconecta
- **WHEN** el cliente cierra la conexión (por ejemplo, cierra la pestaña) durante la generación
- **THEN** el sistema detiene la generación y guarda la respuesta parcial como "cancelada"

### Requirement: Errores del proveedor de IA
Si el proveedor de IA falla durante la generación, el sistema SHALL enviar un evento de error con un mensaje comprensible, guardar la respuesta parcial con estado "error" y no exponer detalles internos.

#### Scenario: Fallo a mitad de respuesta
- **WHEN** el proveedor devuelve un error después de haber enviado parte de la respuesta
- **THEN** el cliente recibe un evento de error, el flujo se cierra y el mensaje queda guardado con el texto parcial y estado "error"

#### Scenario: Límite de peticiones del proveedor
- **WHEN** el proveedor rechaza la petición por exceso de peticiones tras los reintentos
- **THEN** el cliente recibe un evento de error indicando que lo intente de nuevo en unos momentos

### Requirement: Rechazo del modelo
Si el modelo rehúsa responder, el sistema SHALL informar al usuario de que no se pudo generar una respuesta para esa petición y guardar el mensaje con estado "rechazado".

#### Scenario: Petición rechazada por el modelo
- **WHEN** el proveedor indica que el modelo rechazó la petición
- **THEN** el cliente recibe un aviso de rechazo y el mensaje queda guardado con estado "rechazado"

### Requirement: Respuesta truncada por longitud
Si la respuesta alcanza el límite máximo de tokens configurado, el sistema SHALL guardarla con estado "truncado" e indicarlo en el evento final.

#### Scenario: Límite de longitud alcanzado
- **WHEN** la generación se detiene por alcanzar el máximo de tokens
- **THEN** el evento final indica que la respuesta está truncada y la interfaz lo muestra al usuario
