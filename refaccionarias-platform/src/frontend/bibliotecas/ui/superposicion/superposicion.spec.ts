import { Component, TemplateRef, inject, viewChild } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { SuperposicionServicio } from './superposicion.servicio';
import {
  ContextoSuperposicion,
  DATOS_SUPERPOSICION,
  RefSuperposicion,
} from './superposicion.tipos';

@Component({
  template: `
    <label for="fondo">Dato de fondo</label>
    <input id="fondo" />
    <button id="abre">Abrir</button>
    <ng-template #plantilla let-datos let-ref="ref">
      <p class="de-plantilla">{{ datos }}</p>
      <button class="cierra-con-resultado" (click)="ref.cerrar('desde plantilla')">Aceptar</button>
    </ng-template>
  `,
})
class Pantalla {
  readonly plantilla =
    viewChild.required<TemplateRef<ContextoSuperposicion<string, string>>>('plantilla');
}

@Component({
  template: `
    <label for="uno">Uno</label>
    <input id="uno" />
    <label for="dos">Dos</label>
    <input id="dos" />
    <button id="final" (click)="ref.cerrar('listo')">Aceptar</button>
  `,
})
class Formulario {
  readonly ref = inject(RefSuperposicion);
  readonly datos = inject(DATOS_SUPERPOSICION);
}

@Component({ template: `<p>Solo texto, sin controles.</p>` })
class SoloTexto {}

/** jsdom no calcula geometría: el CDK ignora como "no visibles" los controles sin ella. */
function simularGeometria() {
  const original = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth');
  Object.defineProperty(HTMLElement.prototype, 'offsetWidth', {
    configurable: true,
    get: () => 1,
  });
  return () => {
    if (original) Object.defineProperty(HTMLElement.prototype, 'offsetWidth', original);
    else delete (HTMLElement.prototype as unknown as Record<string, unknown>)['offsetWidth'];
  };
}

function teclear(tecla: string, destino: Element = document.activeElement ?? document.body) {
  const evento = new KeyboardEvent('keydown', {
    key: tecla,
    keyCode: tecla === 'Escape' ? 27 : 0,
    bubbles: true,
    cancelable: true,
  });
  destino.dispatchEvent(evento);
  return evento;
}

describe('Panel lateral y diálogo (IT-006 T4, criterio 4; diseno-interfaz.md §4 y §9)', () => {
  let restaurar: () => void;
  let f: ComponentFixture<Pantalla>;
  let servicio: SuperposicionServicio;

  const abre = () => f.nativeElement.querySelector('#abre') as HTMLButtonElement;
  const contenedor = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const dialogo = () =>
    document.querySelector('[role="dialog"], [role="alertdialog"]') as HTMLElement;
  const estable = async () => {
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
  };

  beforeEach(() => {
    restaurar = simularGeometria();
    f = TestBed.createComponent(Pantalla);
    f.detectChanges();
    servicio = TestBed.inject(SuperposicionServicio);
    abre().focus();
  });

  afterEach(() => {
    servicio.cerrarTodo();
    restaurar();
  });

  describe('diálogo', () => {
    it('es role=dialog, aria-modal y su título está enlazado con aria-labelledby; axe sin violaciones', async () => {
      servicio.abrirDialogo(Formulario, { titulo: 'Aplicar descuento' });
      await estable();
      const d = dialogo();
      expect(d.getAttribute('role')).toBe('dialog');
      expect(d.getAttribute('aria-modal')).toBe('true');
      const titulo = document.getElementById(d.getAttribute('aria-labelledby')!);
      expect(titulo?.textContent).toContain('Aplicar descuento');
      expect(contenedor().querySelector('.ui-dialogo')).not.toBeNull();
      expect(await violacionesAxe(contenedor())).toEqual([]);
    });

    it('rol alertdialog para confirmar algo irreversible', async () => {
      servicio.abrirDialogo(SoloTexto, { titulo: '¿Cancelar la operación?', rol: 'alertdialog' });
      await estable();
      expect(dialogo().getAttribute('role')).toBe('alertdialog');
      expect(await violacionesAxe(contenedor())).toEqual([]);
    });

    it('el foco inicial va al primer control del cuerpo', async () => {
      servicio.abrirDialogo(Formulario, { titulo: 'Formulario' });
      await estable();
      expect((document.activeElement as HTMLElement).id).toBe('uno');
    });

    it('sin controles en el cuerpo, el foco va al botón de cerrar', async () => {
      servicio.abrirDialogo(SoloTexto, { titulo: 'Aviso' });
      await estable();
      expect(document.activeElement?.getAttribute('aria-label')).toBe('Cerrar');
    });

    it('con el fondo: no cierra por omisión y cierra con cerrarConFondo', async () => {
      const ref = servicio.abrirDialogo(Formulario, { titulo: 'Uno' });
      let cerrado = false;
      ref.cerrado.subscribe(() => (cerrado = true));
      await estable();
      (document.querySelector('.ui-fondo') as HTMLElement).click();
      await estable();
      expect(cerrado).toBe(false);
      expect(dialogo()).not.toBeNull();
      ref.cerrar();

      const otro = servicio.abrirDialogo(Formulario, { titulo: 'Dos', cerrarConFondo: true });
      otro.cerrado.subscribe(() => (cerrado = true));
      await estable();
      (document.querySelector('.ui-fondo') as HTMLElement).click();
      await estable();
      expect(cerrado).toBe(true);
    });
  });

  describe('panel lateral', () => {
    it('queda a la derecha, es dialog modal con título enlazado y axe sin violaciones', async () => {
      servicio.abrirPanel(Formulario, { titulo: 'Ficha de detalle' });
      await estable();
      const d = dialogo();
      expect(d.getAttribute('aria-modal')).toBe('true');
      expect(document.getElementById(d.getAttribute('aria-labelledby')!)?.textContent).toContain(
        'Ficha de detalle',
      );
      const panel = contenedor().querySelector('.ui-panel-lateral') as HTMLElement;
      expect(panel).not.toBeNull();
      expect(panel.style.width).toBe('var(--ticket-width)');
      expect((panel.parentElement as HTMLElement).style.justifyContent).toBe('flex-end');
      expect(await violacionesAxe(contenedor())).toEqual([]);
    });

    it('con el fondo: cierra por omisión', async () => {
      const ref = servicio.abrirPanel(Formulario, { titulo: 'Panel' });
      let cerrado = false;
      ref.cerrado.subscribe(() => (cerrado = true));
      await estable();
      (document.querySelector('.ui-fondo') as HTMLElement).click();
      await estable();
      expect(cerrado).toBe(true);
      expect(dialogo()).toBeNull();
    });

    it('ancho amplio', async () => {
      servicio.abrirPanel(Formulario, { titulo: 'Ancho', ancho: 'amplio' });
      await estable();
      const panel = contenedor().querySelector('.ui-panel-lateral') as HTMLElement;
      expect(panel.style.width).toContain('var(--ticket-width) * 1.5');
    });
  });

  describe('foco atrapado (criterio 4)', () => {
    it('el CDK pone anclas de foco y al salir por el final vuelve al primero (y viceversa)', async () => {
      servicio.abrirDialogo(Formulario, { titulo: 'Atrapa' });
      await estable();
      const anclas = document.querySelectorAll<HTMLElement>('.cdk-focus-trap-anchor');
      expect(anclas).toHaveLength(2);
      const [inicio, fin] = Array.from(anclas);
      // Tab desde el último control cae en el ancla final: el foco vuelve al primer control.
      (document.querySelector('#final') as HTMLElement).focus();
      fin.focus();
      expect((document.activeElement as HTMLElement).getAttribute('aria-label')).toBe('Cerrar');
      // Mayús+Tab desde el primero cae en el ancla inicial: el foco va al último.
      inicio.focus();
      expect((document.activeElement as HTMLElement).id).toBe('final');
      // Y siempre dentro del diálogo.
      expect(dialogo().contains(document.activeElement)).toBe(true);
    });
  });

  describe('Esc y devolución del foco (criterio 4)', () => {
    it('Esc cierra y el foco vuelve al elemento que lo abrió', async () => {
      const ref = servicio.abrirDialogo(Formulario, { titulo: 'Esc' });
      let resultado: unknown = 'sin cerrar';
      ref.cerrado.subscribe((r) => (resultado = r));
      await estable();
      expect(document.activeElement).not.toBe(abre());
      const evento = teclear('Escape');
      await estable();
      expect(evento.defaultPrevented).toBe(true);
      expect(dialogo()).toBeNull();
      expect(resultado).toBeUndefined();
      expect(document.activeElement).toBe(abre());
    });

    it('Esc también cierra un panel y le devuelve el foco', async () => {
      servicio.abrirPanel(Formulario, { titulo: 'Panel Esc' });
      await estable();
      teclear('Escape');
      await estable();
      expect(dialogo()).toBeNull();
      expect(document.activeElement).toBe(abre());
    });

    it('con un diálogo sobre un panel, Esc cierra solo el de arriba', async () => {
      servicio.abrirPanel(Formulario, { titulo: 'Abajo' });
      await estable();
      servicio.abrirDialogo(SoloTexto, { titulo: 'Arriba' });
      await estable();
      teclear('Escape');
      await estable();
      const abiertos = document.querySelectorAll('[role="dialog"]');
      expect(abiertos).toHaveLength(1);
      expect(abiertos[0].textContent).toContain('Abajo');
    });

    it('la X de cerrar cierra y devuelve el foco', async () => {
      servicio.abrirDialogo(Formulario, { titulo: 'X' });
      await estable();
      (document.querySelector('[aria-label="Cerrar"]') as HTMLButtonElement).click();
      await estable();
      expect(dialogo()).toBeNull();
      expect(document.activeElement).toBe(abre());
    });
  });

  describe('pantalla de fondo conservada', () => {
    it('no se destruye ni pierde lo escrito mientras está abierto ni al cerrar', async () => {
      const campo = f.nativeElement.querySelector('#fondo') as HTMLInputElement;
      campo.value = 'sin guardar';
      const ref = servicio.abrirPanel(Formulario, { titulo: 'Detalle' });
      await estable();
      expect(f.nativeElement.querySelector('#fondo')).toBe(campo);
      expect(campo.value).toBe('sin guardar');
      // Mientras está abierto, el fondo se oculta a los lectores de pantalla (aria-modal).
      expect(document.body.contains(campo)).toBe(true);
      ref.cerrar();
      await estable();
      expect(f.nativeElement.querySelector('#fondo')).toBe(campo);
      expect(campo.value).toBe('sin guardar');
    });
  });

  describe('contenido', () => {
    it('un componente recibe la referencia y los datos por inyección y cierra con resultado', async () => {
      const ref = servicio.abrirDialogo<string, number>(Formulario, {
        titulo: 'Con datos',
        datos: 42,
      });
      let resultado: string | undefined;
      ref.cerrado.subscribe((r) => (resultado = r));
      await estable();
      (document.querySelector('#final') as HTMLButtonElement).click();
      await estable();
      expect(resultado).toBe('listo');
    });

    it('una plantilla recibe los datos como $implicit y la referencia en el contexto', async () => {
      const ref = servicio.abrirPanel<string, string>(f.componentInstance.plantilla(), {
        titulo: 'Plantilla',
        datos: 'dato de plantilla',
      });
      let resultado: string | undefined;
      ref.cerrado.subscribe((r) => (resultado = r));
      await estable();
      expect(document.querySelector('.de-plantilla')?.textContent).toBe('dato de plantilla');
      (document.querySelector('.cierra-con-resultado') as HTMLButtonElement).click();
      await estable();
      expect(resultado).toBe('desde plantilla');
      expect(dialogo()).toBeNull();
    });

    it('cerrarTodo cierra todo lo abierto', async () => {
      servicio.abrirPanel(Formulario, { titulo: 'A' });
      servicio.abrirDialogo(SoloTexto, { titulo: 'B' });
      await estable();
      servicio.cerrarTodo();
      await estable();
      expect(dialogo()).toBeNull();
    });
  });
});
