import { ChangeDetectionStrategy, Component } from '@angular/core';
import { Cascaron } from './cascaron/cascaron';

@Component({
  selector: 'app-root',
  imports: [Cascaron],
  template: '<app-cascaron />',
  styles: ':host { display: block; height: 100%; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {}
