![license](https://img.shields.io/github/license/tanitaka-tech/NestedDIContainer)
[nuget](https://www.nuget.org/packages/NestedDIContainer/)

## Pros
- Super fast and lightweight
- Simple and easy to use
- Minimal GC pressure

Benchmark against Unity3d compatible containers.
![Benchmark](https://github.com/user-attachments/assets/f26f151a-af22-48d7-bb43-b9dcc97cf0ef)

## Installation ☘️

### Install via Package Manager
// TODO:

### Install via nuget
1. Run the following:
```
// TODO:
```

## コンパイル時のメンバー注入（Unity 6）

対象のトップレベルクラスを `partial` にし、`[GenerateInjection]` を追加します。
呼び出し側は従来どおり `ScopeContainer.Inject` を使用します。Unity のスコープから注入する場合も同じ API が使われます。

```csharp
using TanitakaTech.NestedDIContainer.Runtime;

[GenerateInjection]
public partial class Controller
{
    [Inject] private ILogger _logger;
}
```

- 生成対象は単一の宣言を持つ非ジェネリック具象クラスです。参照型の書き込み可能なフィールドとプロパティを、非公開メンバーも含めて処理します。Unity の `MonoBehaviour` を直接継承するクラスにも適用できます。
- 注入順は必須フィールド、任意フィールド、必須プロパティ、任意プロパティです。各グループ内は宣言順です。`[InjectOptional]` は従来どおり `USE_INJECT_OPTIONAL` が有効な場合に使用でき、依存未登録時は `null` を代入します。
- 生成器がない場合、アノテーションがない場合、実行時の型が生成対象の派生型の場合、および注入に対応外の宣言メンバーが関わる場合は、型全体を従来のリフレクションで処理します。依存解決に失敗したときは例外を返します。呼び出しを繰り返すと、その都度注入します。
- 生成経路は静的に参照される型付き代入とインターフェース呼び出しを使用します。反射経路に必要なメンバーには、使用先の Managed Stripping Level に応じて従来どおり保持設定をしてください。

リポジトリ内の `src/NestedDIContainer/Analyzers/NestedDIContainer.Generator.dll` は `RoslynAnalyzer` として Unity に取り込まれ、ランタイムの asmdef を参照するアセンブリにも適用されます。
Unity 6 の [Source Generator の手順](https://docs.unity3d.com/6000.0/Documentation/Manual/create-source-generator.html) に合わせて .NET Standard 2.0 と Roslyn 4.3.0 を使用します。
別の Roslyn バージョンを使う Editor では、生成器を含まない状態でもランタイム API と反射経路を使用できます。

### 生成器の再ビルドと回帰試験

.NET 9 SDK を使用します。

```sh
dotnet build 'SourceGenerator~' -c Release
cp 'SourceGenerator~/bin/Release/netstandard2.0/NestedDIContainer.Generator.dll' src/NestedDIContainer/Analyzers/
dotnet run --project 'SourceGenerator~/Verification' -c Release
dotnet run --project 'SourceGenerator~/Verification' -c Release -p:PackagedGenerator=true
dotnet run --project 'SourceGenerator~/Verification' -c Release -p:GenerateInjection=false
dotnet run --project 'SourceGenerator~/Verification' -c Release -p:OptionalInjection=false
```

### 継承する型の注入

同じアセンブリに注入を行う基底型があるクラスと、外部アセンブリの基底型を持つクラスでは、ランタイムが従来と同じメンバー一覧を使います。生成器が対応する実行時の型の宣言メンバーだけを型付きで代入し、基底型から見えるメンバーは従来どおりリフレクションで処理します。メンバーの宣言型も照合するため、同名メンバーを別のスロットへ代入しません。基底型の private メンバーは従来の探索に従い、派生インスタンスへ追加で注入されません。対応外の宣言を持つクラスや生成器がない場合には、型全体でリフレクションを使います。
