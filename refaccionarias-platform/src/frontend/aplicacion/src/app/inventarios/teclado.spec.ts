import { TestBed } from '@angular/core/testing';
import { Type } from '@angular/core';
import {
  asentar,
  boton,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes, responderMotivos, SALDO_A } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Ajustes } from './ajustes';
import { Almacenes } from './almacenes';
import { Conteos } from './conteos';
import { Existencias } from './existencias';
import { Apertura } from './apertura';
import { Minimos } from './minimos';
import { Traspasos } from './traspasos';

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';

interface Caso {
  nombre: string;
  componente: Type<unknown>;
  permisos: string[];
  /** Texto del botón que abre el formulario. */
  abre: string;
  /** Qué responde la pantalla al abrirse (lista) y al abrir el formulario. */
  lista: string;
  alAbrir?: 'motivos' | 'ninguno';
  boton: string;
}

const CASOS: Caso[] = [
  {
    nombre: 'almacén nuevo',
    componente: Almacenes,
    permisos: ['inv.existencia.consultar', 'core.sucursal.administrar'],
    lista: `${INV}/almacenes?pagina=1&tamano=50`,
    abre: 'Nuevo almacén',
    boton: 'Crear almacén',
  },
  {
    nombre: 'movimiento manual',
    componente: Existencias,
    permisos: ['inv.existencia.consultar', 'inv.movimiento.registrar'],
    lista: `${INV}/saldos?pagina=1&tamano=50`,
    abre: 'Registrar movimiento de Concepto de prueba uno',
    alAbrir: 'motivos',
    boton: 'Registrar movimiento',
  },
  {
    nombre: 'solicitud de ajuste',
    componente: Ajustes,
    permisos: ['inv.ajuste.solicitar', 'inv.existencia.consultar'],
    lista: `${INV}/ajustes?pagina=1&tamano=50`,
    abre: 'Solicitar ajuste',
    alAbrir: 'motivos',
    boton: 'Solicitar ajuste',
  },
  {
    nombre: 'solicitud de traspaso',
    componente: Traspasos,
    permisos: ['inv.traspaso.solicitar', 'inv.existencia.consultar'],
    lista: `${INV}/traspasos?pagina=1&tamano=50&destino=almacen`,
    abre: 'Solicitar traspaso',
    boton: 'Solicitar traspaso',
  },
  {
    nombre: 'apertura de conteo',
    componente: Conteos,
    permisos: ['inv.conteo.ejecutar', 'inv.existencia.consultar'],
    lista: `${INV}/conteos?pagina=1&tamano=50`,
    abre: 'Abrir conteo',
    boton: 'Abrir conteo',
  },
  {
    nombre: 'umbrales de mínimos y máximos',
    componente: Minimos,
    permisos: ['inv.movimiento.registrar'],
    lista: `${INV}/productos-almacen?pagina=1&tamano=50`,
    abre: 'Definir umbrales',
    boton: 'Guardar',
  },
];

describe('Teclado completo en las pantallas que crean documentos (IT-030, criterio 1; diseno-interfaz.md §9)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  for (const c of CASOS) {
    it(`${c.nombre}: se abre desde su botón, todo es alcanzable con Tab, Enter envía y Esc cierra devolviendo el foco`, async () => {
      const ctl = configurar();
      await conSesion(ctl, permisos(...c.permisos));
      const f = TestBed.createComponent(c.componente);
      f.detectChanges();
      if (c.componente !== Almacenes) responderAlmacenes(ctl);
      ctl.expectOne(c.lista).flush(pagina(c.componente === Existencias ? [SALDO_A] : []));
      await asentar(f);
      const el = f.nativeElement as HTMLElement;
      const abre = boton(el, c.abre) as HTMLButtonElement;
      expect(abre.tagName).toBe('BUTTON');
      abre.focus();
      abre.click();
      await asentar(f);
      if (c.alAbrir === 'motivos') {
        responderMotivos(ctl);
        await asentar(f);
      }
      const p = panel();
      // Todo lo que se opera es un control nativo o un combobox con foco; nada con tabindex positivo ni solo de ratón.
      const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(2);
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(p.querySelector('[onclick]')).toBeNull();
      // Enter envía: hay un botón de envío dentro de un formulario.
      const envio = p.querySelector('form button[type="submit"]') as HTMLButtonElement;
      expect(envio).not.toBeNull();
      expect(envio.textContent).toContain(c.boton);
      // Esc cierra sin llamar al servidor y el foco vuelve a quien lo abrió.
      p.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(f);
      expect(document.querySelector('.ui-panel-lateral')).toBeNull();
      expect(document.activeElement).toBe(abre);
      ctl.expectNone((r) => r.method === 'POST' || r.method === 'PUT');
    });
  }

  it('existencia inicial: el orden de Tab es plantilla, almacén y archivo; todo es nativo y con etiqueta', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.movimiento.registrar', 'cat.costo.consultar'));
    const f = TestBed.createComponent(Apertura);
    f.detectChanges();
    responderAlmacenes(ctl);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const controles = Array.from(el.querySelectorAll<HTMLElement>(FOCALIZABLES));
    const nombres = controles.map((c) =>
      c.getAttribute('data-plantilla') !== null
        ? 'plantilla'
        : c.getAttribute('role') === 'combobox'
          ? 'almacen'
          : c.getAttribute('data-archivo') !== null
            ? 'archivo'
            : c.getAttribute('data-simular') !== null
              ? 'simular'
              : 'otro',
    );
    expect(nombres.filter((n) => n !== 'otro')).toEqual(['plantilla', 'almacen', 'archivo']);
    // «Simular» y «Aplicar» están deshabilitados (no entran en el orden de Tab) hasta elegir archivo.
    expect((el.querySelector('[data-simular]') as HTMLButtonElement).disabled).toBe(true);
    expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
    // El archivo tiene su etiqueta y «Aplicar» no se alcanza hasta simular (deshabilitado).
    expect(el.querySelector('label[for="archivo-apertura"]')).not.toBeNull();
    expect((el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    // Enter sobre «Descargar plantilla» (un botón nativo) pide la plantilla del servidor.
    const plantilla = el.querySelector('[data-plantilla]') as HTMLButtonElement;
    plantilla.focus();
    expect(document.activeElement).toBe(plantilla);
    plantilla.click();
    await asentar(f);
    ctl.expectOne(`${INV}/aperturas/plantilla`).flush(new Blob(['x']));
  });
});
