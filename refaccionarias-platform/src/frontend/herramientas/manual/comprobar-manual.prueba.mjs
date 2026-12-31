import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { basename, join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';
import { conBarras, rutaDe } from '../rutas.mjs';
import {
  IMAGENES_PENDIENTES,
  MENSAJES_POR_CARPETA,
  PALABRAS_PROHIBIDAS,
  buscarPalabrasProhibidas,
  cargarMensajes,
  comprobarManual,
  extraerRutas,
  leerPendientes,
  normalizar,
  rutaExiste,
} from './comprobar-manual.mjs';

// Pruebas del guion de comprobación del manual de usuario (IT-1150, parte A): un caso bueno y uno malo por regla.
const FIXTURES = rutaDe('./fixtures/', import.meta.url);
const MANUAL = rutaDe('../../../../docs/manual-usuario/', import.meta.url);
const GUION = rutaDe('./comprobar-manual.mjs', import.meta.url);

/** La lista que trae una imagen pendiente del caso «pendientes» (y la misma repetida, con `./`). */
const LISTA_PENDIENTES = join(FIXTURES, 'regla-2', 'pendientes.txt');
const LISTA_YA_EXISTE = join(FIXTURES, 'regla-2', 'pendientes-ya-existe.txt');
const caso = (regla, tipo) => join(FIXTURES, `regla-${regla}`, tipo);
/** Los errores como «archivo:línea:regla», con el archivo relativo a la carpeta del caso. */
const errores = (carpeta, opciones) =>
  comprobarManual(carpeta, opciones).errores.map(
    (e) => `${conBarras(relative(carpeta, e.archivo))}:${e.linea}:${e.regla}`,
  );

describe('Guion de comprobación del manual (IT-1150)', () => {
  describe('regla 1: palabras prohibidas', () => {
    it('la lista es exactamente la de la ficha, en un solo lugar', () => {
      expect(PALABRAS_PROHIBIDAS).toEqual([
        'ejemplo',
        'demo',
        'demostración',
        'sandbox',
        'example',
        'ficticio',
        'lorem',
        'de prueba',
        'modo pruebas',
        'ambiente de pruebas',
      ]);
    });

    it('la guía de estilo lista las mismas palabras dentro de su bloque exento', () => {
      const guia = readFileSync(join(MANUAL, 'GUIA-DE-ESTILO.md'), 'utf8');
      const bloque = guia
        .split('<!-- palabras-prohibidas:inicio -->')[1]
        .split('<!-- palabras-prohibidas:fin -->')[0];
      const listadas = [...bloque.matchAll(/^- «([^»]+)»/gm)].map((m) => m[1]);
      expect(listadas).toEqual([...PALABRAS_PROHIBIDAS]);
    });

    it('no distingue mayúsculas ni acentos, y encuentra plurales y femeninos', () => {
      expect(normalizar('DEMOSTRACIÓN')).toBe('demostracion');
      expect(buscarPalabrasProhibidas('Modo demostracion')).toEqual(['demostración']);
      expect(buscarPalabrasProhibidas('Clave DEMO.cajero')).toEqual(['demo']);
      expect(buscarPalabrasProhibidas('Por Ejemplo, unos ejemplos')).toEqual(['ejemplo']);
      expect(buscarPalabrasProhibidas('Datos ficticias')).toEqual(['ficticio']);
      expect(buscarPalabrasProhibidas('Base de   pruebas')).toEqual(['de prueba']);
      expect(buscarPalabrasProhibidas('captura-demo.png')).toEqual(['demo']);
    });

    it('no marca palabras de mostrador que solo se parecen', () => {
      expect(
        buscarPalabrasProhibidas('La entrega tiene demora; el ejemplar queda en caja.'),
      ).toEqual([]);
      expect(buscarPalabrasProhibidas('Haga una prueba de impresión; demuestre el cobro.')).toEqual(
        [],
      );
      expect(buscarPalabrasProhibidas('Los demás atajos; las demás pantallas.')).toEqual([]);
    });

    it('bueno: sin errores (con la exención en la guía y los textos visibles limpios)', () => {
      expect(errores(caso(1, 'bueno'), { textos: caso(1, 'bueno-textos') })).toEqual([]);
    });

    it('malo: texto, nombre de archivo, texto alternativo, exención fuera de la guía y texto visible', () => {
      const carpeta = caso(1, 'malo');
      expect(errores(carpeta, { textos: caso(1, 'malo-textos') })).toEqual([
        'imagenes/02-pantalla-demo.png:1:1',
        'capitulo.md:3:1',
        'capitulo.md:5:1',
        'capitulo.md:7:1',
        'capitulo.md:9:1',
        'exencion.md:3:1',
        'exencion.md:5:1',
        'exencion.md:7:1',
        '../malo-textos/01-venta.txt:2:1',
      ]);
    });
  });

  describe('regla 2: imágenes', () => {
    it('bueno: cada imagen citada existe y todas se citan', () => {
      expect(errores(caso(2, 'bueno'))).toEqual([]);
    });
    it('malo: imagen que falta, imagen fuera de imagenes/ e imagen huérfana', () => {
      expect(errores(caso(2, 'malo'))).toEqual([
        'capitulo.md:3:2',
        'capitulo.md:5:2',
        'imagenes/04-sin-citar.png:1:2',
      ]);
    });
    it('con --borrador, la imagen que falta es aviso; la huérfana sigue fallando', () => {
      const r = comprobarManual(caso(2, 'malo'), { borrador: true });
      expect(r.avisos.map((a) => `${basename(a.archivo)}:${a.linea}`)).toEqual(['capitulo.md:3']);
      expect(r.errores.map((e) => `${basename(e.archivo)}:${e.linea}`)).toEqual([
        'capitulo.md:5',
        '04-sin-citar.png:1',
      ]);
    });
  });

  describe('regla 2: imágenes pendientes (IT-1303)', () => {
    const carpeta = caso(2, 'pendientes');
    it('la imagen que falta y está en la lista es aviso y no error', () => {
      const r = comprobarManual(carpeta, { pendientes: ['imagenes/02-turno-abierto.png'] });
      expect(r.errores).toEqual([]);
      expect(r.avisos.map((a) => `${basename(a.archivo)}:${a.linea}:${a.mensaje}`)).toEqual([
        'capitulo.md:5:imagen pendiente «imagenes/02-turno-abierto.png» (IT-1303)',
      ]);
    });
    it('la imagen que falta y no está en la lista sigue siendo error', () => {
      expect(errores(carpeta)).toEqual(['capitulo.md:5:2']);
      expect(errores(carpeta, { pendientes: [] })).toEqual(['capitulo.md:5:2']);
      expect(errores(carpeta, { pendientes: ['imagenes/03-otra.png'] })).toEqual([
        'capitulo.md:5:2',
      ]);
      expect(errores(carpeta, { pendientes: ['otra/imagenes/02-turno-abierto.png'] })).toEqual([
        'capitulo.md:5:2',
      ]);
    });
    it('la de la lista que ya existe es error en la lista, para quitarla', () => {
      const r = comprobarManual(carpeta, {
        pendientes: ['imagenes/02-turno-abierto.png', 'imagenes/01-turno-sin-abrir.png'],
      });
      expect(r.errores).toEqual([
        {
          archivo: 'opción pendientes',
          linea: 1,
          regla: 2,
          mensaje:
            'la imagen pendiente «imagenes/01-turno-sin-abrir.png» ya existe: quítela de la lista de pendientes',
        },
      ]);
      expect(errores(carpeta, { listaPendientes: LISTA_YA_EXISTE })).toEqual([
        '../pendientes-ya-existe.txt:3:2',
      ]);
    });
    it('lee la lista sin comentarios, líneas vacías ni repetidas', () => {
      expect(leerPendientes(LISTA_PENDIENTES)).toEqual([
        { ruta: 'imagenes/02-turno-abierto.png', linea: 3 },
      ]);
      expect(errores(carpeta, { listaPendientes: LISTA_PENDIENTES })).toEqual([]);
    });
    // IT-1450: la lista puede quedar vacía (todas las capturas tomadas); su retiro sigue siendo de la pasada final.
    const problemasDeLaLista = (entradas) => [
      ...(entradas.join('\n') === [...entradas].sort().join('\n') ? [] : ['sin ordenar']),
      ...entradas.filter((e) => !/^([\w.-]+\/)*imagenes\/[^/]+\.png$/.test(e)),
    ];
    it('la lista del manual no trae repetidas ni rutas fuera de una carpeta imagenes/', () => {
      const entradas = leerPendientes(IMAGENES_PENDIENTES).map((e) => e.ruta);
      expect(problemasDeLaLista(entradas)).toEqual([]);
    });
    it('una lista vacía es válida; una entrada mal formada o desordenada sigue fallando', () => {
      expect(problemasDeLaLista([])).toEqual([]);
      expect(problemasDeLaLista(['caja/02-turno.png'])).toEqual(['caja/02-turno.png']);
      expect(problemasDeLaLista(['caja/imagenes/02-turno.txt'])).toEqual([
        'caja/imagenes/02-turno.txt',
      ]);
      expect(problemasDeLaLista(['b/imagenes/x.png', 'a/imagenes/x.png'])).toEqual(['sin ordenar']);
    });
    it('--borrador no cambia: la que falta sin estar en la lista es aviso de borrador', () => {
      const r = comprobarManual(carpeta, { borrador: true, pendientes: [] });
      expect(r.errores).toEqual([]);
      expect(r.avisos.map((a) => a.mensaje)).toEqual([
        'falta la imagen «imagenes/02-turno-abierto.png»',
      ]);
    });
  });

  describe('regla 3: rutas', () => {
    it('extrae las rutas de app.routes.ts, secciones.ts y los rutas.ts, con su raíz', () => {
      const rutas = extraerRutas();
      for (const r of [
        '/venta',
        '/caja/turno',
        '/clientes/terceros/:id',
        '/catalogo/buscar',
        '/administracion/pcs',
        '/existencias/conteos/:id',
        '/ventas/documentos',
        '/credito/por-cobrar',
        '/reportes/:reporte',
      ])
        expect(rutas, r).toContain(r);
      expect(rutas).not.toContain('/ventas/inexistente');
    });
    it('un tramo «:x» acepta cualquier tramo citado, pero no tramos de más', () => {
      const rutas = new Set(['/clientes/terceros/:id']);
      expect(rutaExiste('/clientes/terceros/:id', rutas)).toBe(true);
      expect(rutaExiste('/clientes/terceros/T-100', rutas)).toBe(true);
      expect(rutaExiste('/clientes/terceros/T-100/otra', rutas)).toBe(false);
    });
    it('bueno: rutas que existen', () => {
      expect(errores(caso(3, 'bueno'))).toEqual([]);
    });
    it('malo: rutas que no existen', () => {
      expect(errores(caso(3, 'malo'))).toEqual(['capitulo.md:3:3', 'capitulo.md:5:3']);
    });
  });

  describe('regla 4: enlaces internos', () => {
    it('bueno: archivo, ancla con acento y ancla del mismo archivo', () => {
      expect(errores(caso(4, 'bueno'))).toEqual([]);
    });
    it('malo: archivo que no existe y ancla que no existe', () => {
      expect(errores(caso(4, 'malo'))).toEqual(['a.md:3:4', 'a.md:3:4']);
    });
  });

  describe('regla 5: permisos y mensajes', () => {
    it('bueno: permiso de permisos.md y mensaje idéntico al de *.mensajes.ts', () => {
      expect(errores(caso(5, 'bueno'))).toEqual([]);
    });
    it('malo: permiso inexistente, mensaje inexistente y texto distinto', () => {
      expect(errores(caso(5, 'malo'))).toEqual([
        'capitulo.md:3:5',
        'capitulo.md:5:5',
        'capitulo.md:7:5',
      ]);
    });

    describe('IT-1318: el texto se compara con los mensajes del módulo del capítulo', () => {
      const NUCLEO_FIXTURE = caso(5, 'modulo-nucleo');
      const MANUAL_FIXTURE = caso(5, 'modulo');
      const DE_COTIZACION = 'Otra persona cambió esta cotización. Se recargó; vuelva a guardar.';
      const hallazgos = () =>
        comprobarManual(MANUAL_FIXTURE, {
          fuentes: {
            rutas: new Set(),
            permisos: new Set(),
            mensajes: cargarMensajes(NUCLEO_FIXTURE),
          },
        }).errores.map(
          (e) =>
            `${conBarras(relative(MANUAL_FIXTURE, e.archivo))}:${e.linea}:${e.regla} ${e.mensaje}`,
        );
      const esperado = (texto) =>
        `el texto del mensaje «core.version_obsoleta» no es idéntico; debe decir «${texto}»`;

      it('guarda de qué archivo viene cada texto de la clave repetida', () => {
        const porArchivo = cargarMensajes(NUCLEO_FIXTURE).get('core.version_obsoleta');
        expect([...porArchivo.keys()]).toEqual([
          'ventas/cotizaciones.mensajes.ts',
          'ventas/ventas.mensajes.ts',
        ]);
      });

      it('AC-1318-1: citar el texto del otro módulo da un hallazgo con el texto del módulo propio', () => {
        // `cotizaciones/` está en la tabla: la línea 5 cita el texto de ventas.mensajes.ts.
        expect(hallazgos()).toContain(`cotizaciones/README.md:5:5 ${esperado(DE_COTIZACION)}`);
      });

      it('AC-1318-2: el texto propio, la clave que solo está en otro módulo y la carpeta fuera de la tabla, como hoy', () => {
        // Nada en `cotizaciones/` líneas 3 (texto propio) y 7 (clave solo en ventas); en `otra-carpeta/`, fuera de la
        // tabla, valen los dos textos (líneas 3 y 5) y solo el que no es de ningún archivo da hallazgo, como hoy.
        expect(hallazgos()).toEqual([
          `cotizaciones/README.md:5:5 ${esperado(DE_COTIZACION)}`,
          `otra-carpeta/README.md:7:5 ${esperado(DE_COTIZACION)}`,
        ]);
      });

      it('la tabla nombra carpetas del manual y archivos *.mensajes.ts que existen', () => {
        const NUCLEO = rutaDe('../../bibliotecas/nucleo/', import.meta.url);
        // IT-1333: las rutas con `app/` son relativas a `aplicacion/src`.
        const FUENTES_APLICACION = rutaDe('../../aplicacion/src/', import.meta.url);
        const deLaAplicacion = [];
        for (const [carpeta, archivos] of Object.entries(MENSAJES_POR_CARPETA)) {
          expect(existsSync(join(MANUAL, carpeta)), carpeta).toBe(true);
          for (const a of archivos) {
            const base = a.startsWith('app/') ? FUENTES_APLICACION : NUCLEO;
            if (base === FUENTES_APLICACION) deLaAplicacion.push(a);
            expect(existsSync(join(base, a)), a).toBe(true);
          }
        }
        expect(deLaAplicacion).toEqual([
          'app/taller/actividades.mensajes.ts',
          'app/taller/calidad.mensajes.ts',
          'app/taller/cierre.mensajes.ts',
          'app/taller/entrega.mensajes.ts',
          'app/taller/presupuesto.mensajes.ts',
          'app/taller/surtido.mensajes.ts',
        ]);
      });

      it('IT-1333: una clave de aplicacion/src/app/taller/*.mensajes.ts se reconoce, con su ruta app/taller/…', () => {
        const porArchivo = cargarMensajes().get('tal.calidad.prueba_incorrecta');
        expect(porArchivo?.get('app/taller/calidad.mensajes.ts')).toEqual(
          new Set(['No puede pasar con una prueba incorrecta.']),
        );
        // Los del núcleo siguen relativos a `bibliotecas/nucleo`, y con otra carpeta no se leen los de la aplicación.
        expect(
          cargarMensajes().get('tal.recepcion.ya_aceptada')?.has('taller/taller.mensajes.ts'),
        ).toBe(true);
        expect(cargarMensajes(NUCLEO_FIXTURE).has('tal.calidad.prueba_incorrecta')).toBe(false);
      });
    });
  });

  describe('regla 6: secciones de las plantillas', () => {
    it('bueno: capítulo con las secciones y referencia con la tabla (también revisando solo el capítulo)', () => {
      expect(errores(caso(6, 'bueno'))).toEqual([]);
      expect(errores(join(caso(6, 'bueno'), 'capitulo'))).toEqual([]);
    });
    it('malo: capítulo sin una sección y pantalla sin tabla (también revisando solo el capítulo)', () => {
      expect(errores(caso(6, 'malo'))).toEqual([
        'capitulo/cobrar.md:1:6',
        'capitulo/referencia.md:9:6',
      ]);
      expect(errores(join(caso(6, 'malo'), 'capitulo'))).toEqual([
        'cobrar.md:1:6',
        'referencia.md:9:6',
      ]);
    });
  });

  describe('regla 7: lo excluido', () => {
    it('bueno: Taller solo en un capítulo «después»', () => {
      expect(errores(caso(7, 'bueno'))).toEqual([]);
    });
    it('malo: multisucursal y autorización de equipos en un capítulo normal', () => {
      expect(errores(caso(7, 'malo'))).toEqual([
        'existencias.md:3:7',
        'existencias.md:5:7',
        'existencias.md:7:7',
      ]);
    });
  });

  describe('línea de comandos', () => {
    const correr = (...args) =>
      spawnSync(process.execPath, [GUION, ...args], { encoding: 'utf8', cwd: FIXTURES });
    it('falla con código distinto de cero y «archivo:línea», también por el texto visible', () => {
      const r = correr('regla-1/malo', '--textos', 'regla-1/malo-textos');
      expect(r.status).toBe(1);
      expect(r.stderr).toContain('regla-1/malo/capitulo.md:3: [regla 1]');
      expect(r.stderr).toContain('regla-1/malo-textos/01-venta.txt:2: [regla 1]');
    });
    it('con --borrador, la imagen que falta sale como aviso y la huérfana sigue fallando', () => {
      const r = correr('regla-2/malo', '--borrador');
      expect(r.status).toBe(1);
      expect(r.stderr).toContain('regla-2/malo/capitulo.md:3: aviso [regla 2]');
      expect(r.stderr).toContain('regla-2/malo/imagenes/04-sin-citar.png:1: [regla 2]');
    });
    it('con --pendientes, la imagen de la lista sale como aviso y no falla', () => {
      const r = correr('regla-2/pendientes', '--pendientes', 'regla-2/pendientes.txt');
      expect(r.status).toBe(0);
      expect(r.stderr).toContain(
        'regla-2/pendientes/capitulo.md:5: aviso [regla 2] imagen pendiente «imagenes/02-turno-abierto.png» (IT-1303)',
      );
      expect(r.stdout).toContain('1 aviso(s)');
    });
    it('sin --pendientes, la misma imagen falla', () => {
      const r = correr('regla-2/pendientes');
      expect(r.status).toBe(1);
      expect(r.stderr).toContain('regla-2/pendientes/capitulo.md:5: [regla 2]');
    });
    it('con --pendientes, la imagen de la lista que ya existe falla en «lista:línea»', () => {
      const r = correr('regla-2/pendientes', '--pendientes', 'regla-2/pendientes-ya-existe.txt');
      expect(r.status).toBe(1);
      expect(r.stderr).toContain('regla-2/pendientes-ya-existe.txt:3: [regla 2]');
    });
    it('con --pendientes sin archivo o con uno que no existe, explica el uso', () => {
      expect(correr('regla-2/pendientes', '--pendientes').status).toBe(2);
      expect(correr('regla-2/pendientes', '--pendientes', 'regla-2/no-hay.txt').status).toBe(2);
    });
    it('sin carpeta, explica el uso', () => {
      expect(correr().status).toBe(2);
    });
  });

  it('la carpeta del manual está en orden (con su lista de imágenes pendientes, IT-1303)', () => {
    expect(comprobarManual(MANUAL, { listaPendientes: IMAGENES_PENDIENTES }).errores).toEqual([]);
  });
});
