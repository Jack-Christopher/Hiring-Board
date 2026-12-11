# Contrataciones

El curso está en los comentarios del código. Este archivo solo dice en qué orden leer y dónde está cada pieza en el dibujo.

## Mapa general

Una caja por lugar. La flecha es el dato, no una referencia de compilación.

```mermaid
flowchart TB
  subgraph navegador [Navegador]
    ui[Pantallas]
    tabCache[Cache_de_pestana]
    vivo[SignalR]
  end
  subgraph sitio [Sitio]
    puerta[Auth_CORS_errores_y_version]
    escribe[State_Observer_y_CQS_de_escritura]
    lee[Consultas_Strategy_y_Specification]
    deco[Decorator_de_Redis]
    htmlCache[Output_cache_anonimo]
    outbox[Outbox]
  end
  subgraph datos [Datos]
    sql[(SQL_Server)]
    redis[(Redis)]
    disco[CV_fuera_de_wwwroot]
  end
  subgraph proceso [Worker]
    rabbit[RabbitMQ]
    consumidor[Consumidores]
    reloj[Job_de_reloj]
    aviso[HttpClient_tipado]
  end
  ui --> puerta
  tabCache --> ui
  puerta --> escribe
  puerta --> lee
  lee --> htmlCache
  lee --> deco
  deco --> redis
  deco --> sql
  escribe --> sql
  escribe --> disco
  escribe --> outbox
  escribe --> vivo
  outbox --> rabbit
  rabbit --> consumidor
  consumidor --> sql
  consumidor --> aviso
  reloj --> sql
```

Empieza por el navegador: la pantalla pide, la pestaña recuerda, el socket avisa. El sitio decide quién entra, escribe o lee, y deja el mensaje en el outbox. SQL, Redis y el disco son sitios distintos. El worker no atiende HTTP.

Dónde queda cada parte:

- Pantallas, caché de pestaña y SignalR: la interfaz y la caché de frente.
- Auth, CORS, errores y versión: autorización por recurso, validación del borde HTTP, ProblemDetails, CORS, `/api/v1`, salud, trazas y el id de correlación al entrar.
- Escritura: State, Observer, transacción con el outbox, token de concurrencia, auditoría, verbo PUT, datos que no salen en el JSON.
- Lecturas: consultas, Strategy, Specification, paginación, filtro de borrado lógico.
- Decorator y Redis: caché de fondo, clave versionada, estampida, timeout si Redis no responde.
- Output cache: solo el tablero anónimo.
- SQL: modelo, índices, migraciones, índice único de postulación, historia que no se reescribe.
- Disco: Adapter del CV.
- Outbox, RabbitMQ y consumidores: la cola, la idempotencia, el template method, el reintento y el scope de DI por mensaje.
- Job de reloj: `ExecuteUpdate` de búsquedas vencidas, al lado de la cola y no dentro de ella.
- HttpClient tipado: el aviso al pasar a Contratada.

SOLID no es una caja. Está en cómo esas cajas se hablan: el sitio pide interfaces, y Redis, el disco y RabbitMQ se nombran solo al armar la aplicación.

## Una postulación que cambia de estado

Lee primero la política: sin ella, el resto no debería correr.

```mermaid
flowchart LR
  pantalla[Tablero] --> authz[Politica_del_recurso]
  authz --> estado[State_MoveTo]
  estado --> tx[Transaccion_SQL]
  tx --> fila[Postulacion_y_token]
  tx --> historia[Auditoria]
  tx --> bandeja[Outbox]
  bandeja --> rabbit[RabbitMQ]
  rabbit --> worker[Consumidor]
  worker --> hecho[Idempotencia]
  estado --> hub[SignalR]
  estado --> cache[Invalida_version_Redis]
```

Si el proceso muere después de la transacción y antes de RabbitMQ, la fila del outbox sigue. El segundo intento del consumidor no duplica la historia: la historia se escribió en la transacción, no en el consumidor.

## Una lectura del tablero

Empieza por la pestaña. Lo que muestra al instante puede estar viejo.

```mermaid
flowchart LR
  pestana[sessionStorage] --> pagina[Pantalla]
  pagina --> http[GET_anonimo]
  http --> output[Output_cache]
  output --> deco[Decorator]
  deco --> redis[(Redis)]
  deco --> sql[(SQL_Server)]
```

La pestaña pinta lo último que guardó y después lo reemplaza. Output cache solo si no hay usuario. Redis solo si la clave de esa versión existe. Si Redis no contesta a tiempo, la flecha sigue hacia SQL.

## Los dos trabajos del worker

Son dos flechas que no se esperan.

```mermaid
flowchart TB
  reloj[PeriodicTimer] --> update["ExecuteUpdate de vencidas"]
  cola[Mensaje_de_RabbitMQ] --> plantilla[Template_method]
  plantilla --> ya[Ya_procesado]
  plantilla --> trabajo[Auditoria_o_aviso]
  trabajo --> http[HttpClient_si_contrato]
```

El reloj no espera un mensaje. El mensaje no espera al reloj. Juntarlos en un solo loop es lo que después no se sabe operar: un broker caído frenaría el cierre por fecha, o un cierre lento atrasaría los avisos. Por eso viven en el mismo proceso y en dos clases.

## Índice

Cada línea es un archivo y la caja del mapa. La explicación está en los comentarios de ese archivo.

### Pantallas

- Tablero público, ficha y postulación: `Views/Jobs`, `Controllers/JobsController.cs`. Caja: Pantallas.
- Mis postulaciones y perfil: `Views/Applications`, `Views/Profile`. Caja: Pantallas.
- Embudo, búsquedas y tablero del reclutador: `Views/Dashboard`, `Views/Recruiter`, `Views/Pipeline`. Caja: Pantallas.
- Barra pública y lateral: `Views/Shared/_Layout.cshtml`, `wwwroot/css/site.css`. Caja: Pantallas.

### Consultas

- Embudo, ranking, búsquedas quietas y ficha partida: `Hiring/HiringQueries.cs`. Caja: Consultas_Strategy_y_Specification.
- Tablero en SQL: `Hiring/JobBoard.cs` (`SqlJobBoard`). Caja: Consultas_Strategy_y_Specification.

### Las tres cachés

- Redis, versión y estampida: `Hiring/CacheAside.cs` y el decorador en `Hiring/JobBoard.cs`. Caja: Decorator_de_Redis.
- HTML anónimo: `Hiring/AnonymousBoardCachePolicy.cs`. Caja: Output_cache_anonimo.
- Pestaña: `wwwroot/js/jobs.js`. Caja: Cache_de_pestana.

### Outbox y consumidor

- Publicar en la misma transacción: `Hiring/Workflows.cs` y `Hiring/Handlers.cs`. Caja: Outbox.
- Cliente y topología: `Messaging/RabbitTopology.cs`, `Messaging/BusRegistration.cs`. Caja: RabbitMQ. Es `RabbitMQ.Client`, Apache-2.0, sin licencia.
- Entrega después del commit: `Messaging/OutboxDispatcher.cs`. Caja: Outbox.
- Secuencia compartida y los dos consumidores: `Messaging/IdempotentConsumer.cs`, `WebApplication1.Worker/HiringQueueHost.cs`, `WebApplication1.Worker/Consumers/HiringConsumers.cs`. Caja: Consumidores.

### Job de reloj

- `WebApplication1.Worker/CloseExpiredPostingsJob.cs`. Caja: Job_de_reloj.

## Arranque local

`docker compose up` levanta SQL Server, Redis, RabbitMQ, el sitio en el puerto 8080 y el worker. Las contraseñas de ejemplo están en `.env.example`. En Development el sitio crea un admin, un reclutador y un candidato de ejemplo; las claves están en `appsettings.Development.json` y no sirven fuera de esta máquina.
