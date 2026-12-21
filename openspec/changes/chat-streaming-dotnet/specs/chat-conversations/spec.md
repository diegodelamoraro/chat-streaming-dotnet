# Spec Delta

## Purpose

Gestiona el ciclo de vida de las conversaciones de cada usuario y conserva su historial de mensajes para poder retomarlas más tarde.

## ADDED Requirements

### Requirement: Crear conversación
El sistema SHALL permitir a un usuario autenticado crear una conversación vacía, opcionalmente indicando un título y un modelo. Si no indica título, se usará "Nueva conversación"; si no indica modelo, se usará el modelo por defecto.

#### Scenario: Crear con valores por defecto
- **WHEN** el usuario crea una conversación sin título ni modelo
- **THEN** el sistema devuelve la conversación con su id, el título "Nueva conversación", el modelo por defecto y la fecha de creación

#### Scenario: Crear con un modelo no habilitado
- **WHEN** el usuario crea una conversación indicando un modelo que no está habilitado
- **THEN** el sistema rechaza la petición con un error de validación

### Requirement: Listar conversaciones
El sistema SHALL devolver las conversaciones del usuario ordenadas por última actividad (la más reciente primero), con paginación de como máximo 50 elementos por página.

#### Scenario: Listado ordenado
- **WHEN** el usuario pide su lista de conversaciones
- **THEN** recibe solo sus conversaciones, ordenadas por última actividad, con id, título, modelo, fecha de última actividad y coste acumulado

#### Scenario: Paginación
- **WHEN** el usuario tiene más conversaciones que el tamaño de página solicitado
- **THEN** el sistema devuelve la página pedida e indica si existen más páginas

### Requirement: Consultar historial de una conversación
El sistema SHALL devolver todos los mensajes de una conversación en orden cronológico, indicando para cada uno su rol (usuario o asistente), contenido, fecha y estado.

#### Scenario: Abrir una conversación
- **WHEN** el usuario abre una de sus conversaciones
- **THEN** recibe todos sus mensajes en orden cronológico

### Requirement: Renombrar conversación
El sistema SHALL permitir cambiar el título de una conversación. El título MUST tener entre 1 y 100 caracteres tras eliminar espacios en los extremos.

#### Scenario: Renombrado correcto
- **WHEN** el usuario cambia el título a un texto válido
- **THEN** la conversación queda con el nuevo título

#### Scenario: Título vacío
- **WHEN** el usuario intenta poner un título vacío o de solo espacios
- **THEN** el sistema rechaza el cambio con un error de validación

### Requirement: Título automático
Tras la primera respuesta completada del asistente en una conversación con el título por defecto, el sistema SHALL asignarle un título generado a partir del primer mensaje del usuario, de como máximo 60 caracteres.

#### Scenario: Primera respuesta completada
- **WHEN** termina la primera respuesta del asistente en una conversación titulada "Nueva conversación"
- **THEN** la conversación pasa a tener un título descriptivo de como máximo 60 caracteres

#### Scenario: Título puesto por el usuario
- **WHEN** el usuario ya renombró la conversación antes de la primera respuesta
- **THEN** el sistema conserva el título del usuario

### Requirement: Eliminar conversación
El sistema SHALL permitir eliminar una conversación junto con todos sus mensajes y datos de consumo asociados. La eliminación es definitiva.

#### Scenario: Eliminación correcta
- **WHEN** el usuario elimina una de sus conversaciones
- **THEN** la conversación deja de aparecer en el listado y su historial ya no se puede consultar

### Requirement: Aislamiento entre usuarios
Un usuario MUST NOT poder ver, modificar, eliminar ni enviar mensajes a conversaciones de otro usuario.

#### Scenario: Acceso a una conversación ajena
- **WHEN** un usuario intenta leer, renombrar, eliminar o escribir en una conversación que pertenece a otro usuario
- **THEN** el sistema responde 404, igual que si la conversación no existiera

### Requirement: Persistencia del historial
Cada mensaje del usuario y cada respuesta del asistente SHALL guardarse de forma persistente, de modo que el historial se conserve tras recargar la página o reiniciar el servidor.

#### Scenario: Recarga de la página
- **WHEN** el usuario recarga la aplicación después de conversar
- **THEN** al abrir la conversación ve los mismos mensajes que antes de recargar
