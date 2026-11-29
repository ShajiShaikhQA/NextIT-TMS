import { Component } from '@angular/core';
import { SharedModule } from 'src/app/theme/shared/shared.module';

@Component({
  selector: 'app-access-control',
  imports: [SharedModule],
  templateUrl: './access-control.html'
})
export class AccessControl {}
