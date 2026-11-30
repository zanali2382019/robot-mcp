# الدليل الشامل لتثبيت وتشغيل إضافة Robot Structural Analysis 2025 MCP

هذا الدليل يشرح بالتفصيل الدقيق آلية عمل المشروع، وطريقة تثبيته على الجهاز الحالي أو أي جهاز جديد، وتفعيله داخل **Autodesk Robot Structural Analysis Professional 2025**، وربطه مع **Claude Desktop** و**Cursor**.

---

## 1. البنية المعمارية للمشروع

يتكون المشروع من جزأين رئيسيين:

1. **خادم MCP (`server/`)** — مبني بـ TypeScript / Node.js (`server/build/index.js`)، يستقبل أوامر الذكاء الاصطناعي عبر `stdio` ويحولها إلى طلبات JSON-RPC 2.0 عبر TCP على المنفذ `127.0.0.1:8080`.
2. **إضافة Robot 2025 الداخلية وجسر COM (`robot-bridge/`)** — مبنية بـ C# (.NET Framework 4.x x64) ضد مكتبة `Interop.RobotOM.dll`:
   - **`robot-bridge/bin/RobotMCPAddIn.dll`**: إضافة أصلية (`IRobotAddIn`) تعمل **داخل عملية `robot.exe` نفسها** وتتصل مباشرة بالمشروع المفتوح، وتضيف الأمر **`Robot MCP: Status`** في قائمة **`Add-Ins`** داخل Robot 2025.
   - **`robot-bridge/bin/RobotMCPBridge.exe`**: جسر مستقل للاتصال الخارجي عند الحاجة (أو لفتح Robot برمجياً).

---

## 2. المتطلبات الأساسية على أي جهاز

قبل البدء، تأكد من توفر التالي على نظام Windows (64-bit):
1. **Autodesk Robot Structural Analysis Professional 2025** مثبت على الجهاز.
2. **Node.js 20 أو أحدث** *(اختياري — إذا لم يكن مثبتاً، يقوم `setup.bat` بتثبيته أو تنزيله تلقائياً)*.
3. **Git** (اختياري؛ يمكنك تحميل المشروع كملف ZIP من GitHub إذا لم يكن Git مثبتاً).

> **ملاحظة:** لا حاجة لتثبيت Visual Studio أو .NET SDK؛ لأن سكربت البناء يستخدم مترجم `.NET Framework 4.x` (`csc.exe` و`regasm.exe`) المدمج افتراضياً في Windows.

---

## 3. التثبيت التلقائي السريع (الطريقة الموصى بها)

عند تنزيل المشروع على أي جهاز جديد:

1. افتح PowerShell في **المجلد الأب** الذي تريد وضع المشروع فيه (مثلاً `C:\MCP` — **لا تفتحه داخل مجلد `robot-mcp` مسبقاً حتى لا يتكرر المسار**):
   ```powershell
   mkdir C:\MCP -Force
   cd C:\MCP
   git clone https://github.com/zanali2382019/robot-mcp.git
   cd robot-mcp
   ```
   سينتج عن ذلك المسار الصحيح: `C:\MCP\robot-mcp`.
   *(أما إذا كان المشروع موجوداً لديك مسبقاً على الجهاز، فلا تستخدم `git clone`؛ فقط ادخل إلى `C:\MCP\robot-mcp` ونفّذ `git pull` لجلب التحديثات، أو فك ضغط ملف ZIP في `C:\MCP\robot-mcp` عند التحميل اليدوي).*
2. انقر نقراً مزدوجاً على الملف **`setup.bat`** في المجلد الرئيسي (أو شغّل `install.ps1` من PowerShell):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```
3. سيقوم المثبّت تلقائياً بالخطوات التالية:
   - التحقق من وجود `Node.js`.
   - تثبيت حزم `server/` (`npm install`) وبناء الخادم (`npm run build`).
   - البحث تلقائياً عن ملف `Interop.RobotOM.dll` عبر سجل Windows والمسارات القياسية.
   - ترجمة وبناء `RobotMCPAddIn.dll` و`RobotMCPBridge.exe`.
   - طلب صلاحيات المسؤول (نافذة UAC — اضغط **Yes**) لتسجيل `RobotMCP.AddIn` في النظام وفي سجل Robot 2025.
   - تحديث ملفات إعدادات **Claude Desktop** و**Cursor** تلقائياً بالمسار الصحيح للمشروع على ذلك الجهاز (مع الحفاظ على أي خوادم MCP أخرى موجودة).

---

## 4. التثبيت اليدوي خطوة بخطوة (عند الحاجة)

إذا أردت تنفيذ الخطوات يدوياً:

1. **بناء خادم MCP:**
   ```powershell
   cd server
   npm install
   npm run build
   cd ..
   ```
2. **بناء الإضافة والجسر:**
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\robot-bridge\build.ps1
   ```
3. **تسجيل الإضافة في Robot 2025 (يتطلب موافقة UAC):**
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\robot-bridge\register-addin.ps1
   ```

---

## 5. تفعيل الإضافة داخل Robot 2025

يتم تنفيذ هذه الخطوة **مرة واحدة** بعد التثبيت:

1. افتح **Autodesk Robot Structural Analysis Professional 2025** وافتح أي مشروع (أو أنشئ مشروعاً جديداً).
2. من القائمة العلوية اختر **`Add-Ins`** ← **`Add-Ins Manager...`**.
3. حمّل الإضافة **`RobotMCP.AddIn`** (وتأكد من ظهور علامة الصح الخضراء بجانب `Robot MCP Add-In` / `Robot MCP: Status`).
4. أغلق نافذة `Add-ins Manager`.
5. للتحقق في أي وقت: اضغط **`Add-Ins`** ← **`Robot MCP: Status`**. يجب أن تظهر نافذة تؤكد:
   - `Robot Structural Analysis 2025 MCP Add-In is ACTIVE.`
   - `Listening on: 127.0.0.1:8080`
   - اسم المشروع النشط ونوع المنشأ.

---

## 6. الربط مع Claude Desktop وCursor

إذا لم يتم التحديث تلقائياً عبر `setup.bat`، أضف المقطع التالي داخل قسم `"mcpServers"` (مع استبدال المسار بالمسار الفعلي للمشروع على جهازك):

```json
{
  "mcpServers": {
    "robot-mcp": {
      "command": "node",
      "args": ["c:/MCP/robot-mcp/server/build/index.js"]
    }
  }
}
```

- **مسار ملف إعدادات Claude Desktop:**
  `%AppData%\Claude\claude_desktop_config.json`
  *(أو من داخل البرنامج: `Settings` ← `Developer` ← `Edit Config` — ثم أعد تشغيل Claude Desktop بالكامل).*
- **مسار ملف إعدادات Cursor:**
  `%UserProfile%\.cursor\mcp.json`
  *(أو من داخل Cursor: `Settings` ← `Cursor Settings` ← `MCP` — ثم اضغط Refresh).*

---

## 7. الأدوات المدعومة ووحدات القياس

### وحدات القياس في الواجهة البرمجية (SI Units)
تعمل واجهة RobotOM البرمجية دائماً بوحدات النظام الدولي (SI) بغض النظر عن وحدات العرض في واجهة البرنامج:
- **الأطوال والإحداثيات:** متر (`m`)
- **القوى المركزة وردود الأفعال:** نيوتن (`N`)
- **العزوم:** نيوتن·متر (`N·m`)
- **الأحمال الموزعة الخطية:** نيوتن/متر (`N/m`)
- **الأحمال المساحية:** نيوتن/م² (`N/m²` = `Pa`)

### قائمة الأدوات (19 أداة)
| التصنيف | اسم الأداة | الوظيفة |
| --- | --- | --- |
| الاتصال والمشروع | `say_hello` | فحص اتصال الجسر ومعرفة حالة Robot 2025 |
| الاتصال والمشروع | `connect_or_launch_robot` | الاتصال بـ Robot أو تشغيله وإنشاء مشروع جديد |
| الاتصال والمشروع | `get_project_info` | جلب معلومات المشروع وعدد العناصر وحالة النتائج |
| العقد والركائز | `create_nodes` | إنشاء عقد إنشائية بإحداثيات `(x, y, z)` |
| العقد والركائز | `get_nodes` | قراءة العقد الموجودة وإحداثياتها وركائزها |
| العقد والركائز | `set_supports` | تعيين ركائز (`Fixed`, `Pinned`, `Roller`, `Custom`) |
| العناصر والمقاطع | `create_bars` | إنشاء أعمدة/كمرات/عناصر رابطة بين العقد |
| العناصر والمقاطع | `get_bars` | قراءة العناصر وأطوالها ومقاطعها وموادها |
| العناصر والمقاطع | `get_available_sections` | عرض المقاطع والمواد المحمّلة في المشروع |
| العناصر والمقاطع | `set_bar_section` | تعيين مقطع ومادة لعناصر محددة |
| البلاطات والجدران | `create_panel` | إنشاء بلاطة أو جدار من نقاط المحيط مع السماكة والمادة |
| الحذف | `delete_elements` | حذف عقد أو عناصر خطية أو بلاطات أو حالات تحميل |
| الأحمال والتراكيب | `create_load_case` | إنشاء حالة تحميل (`DEAD`, `LIVE`, `WIND`, `SEISMIC`, ...) |
| الأحمال والتراكيب | `add_nodal_load` | إضافة أحمال وعزوم عقدية |
| الأحمال والتراكيب | `add_bar_uniform_load` | إضافة حمل موزع على العناصر الخطية |
| الأحمال والتراكيب | `add_surface_load` | إضافة حمل سطحي موزع على البلاطات |
| الأحمال والتراكيب | `create_load_combination` | إنشاء تراكيب أحمال (`ULS` أو `SLS`) |
| التحليل والنتائج | `run_calculation` | تشغيل التحليل الإنشائي (`Calculate`) |
| التحليل والنتائج | `get_analysis_results` | استخراج الإزاحات، ردود الأفعال، والقوى الداخلية |

---

## 8. استخراج التقارير من Robot 2025

- **تقرير شامل (PDF أو Word):** من داخل Robot اختر **`File`** ← **`Printout Composition...`** ← تبويب **`Simplified printout`** أو **`Templates`** ← ثم **`Preview`** / **`Print`** (لـ PDF) أو أيقونة **Word (`W`)**.
- **جداول النتائج إلى Excel:** افتح أي جدول من **`Results`** (`Reactions`, `Displacements`, `Forces`) ثم انقر بالزر الأيمن واختر **`Save as...`** أو انسخ الجدول إلى Excel.

---

## 9. حل المشكلات الشائعة

- **خطأ `No connection could be made ... 127.0.0.1:8080`:**
  تأكد أن Robot 2025 مفتوح وأن الإضافة مفعّلة (`Add-Ins -> Robot MCP: Status`).
- **تضارب المنفذ `8080` مع برنامج آخر (مثل Revit MCP):**
  عيّن متغير البيئة `ROBOT_MCP_PORT` بقيمة أخرى (مثل `8081`) في Windows وفي إعدادات `"env"` لخادم MCP.
- **فشل `regasm` بسبب الصلاحيات:**
  تأكد من الضغط على **Yes** في نافذة موافقة UAC عند تشغيل `register-addin.ps1` أو `setup.bat`.
- **عدم العثور على `Interop.RobotOM.dll` عند البناء:**
  تأكد من تثبيت Robot 2025، أو أضف مسار ملف `Interop.RobotOM.dll` يدوياً في `robot-bridge/build.ps1`.

