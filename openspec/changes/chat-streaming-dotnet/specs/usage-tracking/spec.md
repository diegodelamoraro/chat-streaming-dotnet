# Spec Delta

## Purpose

Registra cuántos tokens consume cada respuesta del modelo y calcula su coste estimado, para que el usuario vea cuánto cuesta cada mensaje, cada conversación y su uso total.

## ADDED Requirements

### Requirement: Registro de tokens por respuesta
Para cada respuesta del asistente, el sistema SHALL guardar los tokens de entrada y de salida que informa el proveedor, junto con el modelo usado.

#### Scenario: Respuesta completada
- **WHEN** termina una respuesta del asistente
- **THEN** el mensaje queda guardado con sus tokens de entrada, tokens de salida y el modelo que la generó

#### Scenario: Respuesta cancelada o con error
- **WHEN** una respuesta termina cancelada o con error y el proveedor no informa del consumo
- **THEN** el mensaje se guarda con el consumo marcado como "desconocido" y no suma coste

### Requirement: Cálculo de coste estimado
El sistema SHALL calcular el coste estimado de cada respuesta como (tokens de entrada × precio de entrada + tokens de salida × precio de salida) / 1 000 000, en dólares estadounidenses, con los precios del modelo vigentes en el momento de la respuesta, redondeado a 6 decimales.

#### Scenario: Cálculo con precios del modelo
- **WHEN** una respuesta consume 1 200 tokens de entrada y 300 de salida con un modelo de 2 $ y 10 $ por millón
- **THEN** su coste estimado es 0,005400 $

#### Scenario: Cambio de precios posterior
- **WHEN** el operador cambia los precios de un modelo en la configuración
- **THEN** el coste de las respuestas anteriores no cambia

### Requirement: Coste acumulado por conversación
El sistema SHALL mostrar, para cada conversación, el total de tokens de entrada, de salida y el coste estimado acumulado de todas sus respuestas.

#### Scenario: Ver consumo de una conversación
- **WHEN** el usuario abre una conversación
- **THEN** ve el total de tokens y el coste acumulado de esa conversación, y se actualiza al terminar cada nueva respuesta

### Requirement: Resumen de consumo del usuario
El sistema SHALL ofrecer al usuario un resumen de su consumo total y del mes en curso: número de respuestas, tokens de entrada, tokens de salida y coste estimado.

#### Scenario: Consultar resumen
- **WHEN** el usuario consulta su consumo
- **THEN** recibe los totales históricos y los del mes en curso, calculados solo con sus propias conversaciones

### Requirement: Indicación de estimación
La interfaz SHALL indicar que los costes son una estimación basada en los precios configurados, no una factura del proveedor.

#### Scenario: Visualización del coste
- **WHEN** la interfaz muestra un coste
- **THEN** lo acompaña de una indicación de que es un valor estimado
