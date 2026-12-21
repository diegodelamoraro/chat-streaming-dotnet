# Spec Delta

## Purpose

Define qué proveedores y modelos de IA puede usar la aplicación, se configuran sin cambiar código y permiten al usuario elegir el modelo de cada conversación.

## ADDED Requirements

### Requirement: Catálogo de modelos por configuración
El sistema SHALL leer de la configuración la lista de modelos habilitados. Cada modelo MUST indicar un id interno, un nombre visible, su proveedor (Claude, Azure OpenAI, OpenAI u Ollama), el identificador del modelo en el proveedor y el precio por millón de tokens de entrada y de salida.

#### Scenario: Añadir un modelo por configuración
- **WHEN** el operador añade un modelo nuevo a la configuración y reinicia la aplicación
- **THEN** el modelo aparece como disponible sin haber cambiado el código

### Requirement: Modelo por defecto
La configuración SHALL designar exactamente un modelo habilitado como modelo por defecto.

#### Scenario: Configuración sin modelo por defecto válido
- **WHEN** la aplicación arranca y no hay modelo por defecto, o este no está en la lista de habilitados
- **THEN** la aplicación no arranca y registra un error de configuración claro

### Requirement: Validación de credenciales al arrancar
La aplicación SHALL comprobar al arrancar que cada proveedor con modelos habilitados tiene sus credenciales o su endpoint configurados.

#### Scenario: Falta la credencial de un proveedor
- **WHEN** hay un modelo de un proveedor habilitado pero su credencial o endpoint no está configurado
- **THEN** la aplicación no arranca y el error indica qué proveedor está mal configurado, sin mostrar valores secretos

### Requirement: Listar modelos disponibles
El sistema SHALL ofrecer a los usuarios autenticados la lista de modelos habilitados con su id, nombre visible, proveedor, precios y cuál es el modelo por defecto, sin exponer credenciales ni endpoints.

#### Scenario: Consultar modelos
- **WHEN** un usuario autenticado pide la lista de modelos
- **THEN** recibe solo los modelos habilitados y la indicación de cuál es el modelo por defecto

### Requirement: Selección de modelo por conversación
Cada conversación SHALL tener un modelo asignado. El usuario SHALL poder cambiarlo por otro modelo habilitado; el cambio afecta a las respuestas siguientes, no a las ya generadas.

#### Scenario: Cambiar de modelo
- **WHEN** el usuario cambia el modelo de una conversación a otro modelo habilitado
- **THEN** las siguientes respuestas se generan con el nuevo modelo y cada mensaje del asistente indica el modelo que lo generó

#### Scenario: Modelo retirado de la configuración
- **WHEN** el usuario envía un mensaje a una conversación cuyo modelo ya no está habilitado
- **THEN** el sistema genera la respuesta con el modelo por defecto y actualiza el modelo de la conversación

### Requirement: Instrucciones del sistema configurables
El texto de instrucciones del sistema que se envía al modelo SHALL definirse en la configuración y ser el mismo para todos los proveedores.

#### Scenario: Cambiar las instrucciones del sistema
- **WHEN** el operador cambia las instrucciones del sistema en la configuración y reinicia
- **THEN** las nuevas respuestas siguen las nuevas instrucciones con cualquier proveedor
