# AsterMail

.NET 10 と Avalonia UI で作る、メール受信ソフトのデスクトップアプリです。
画面と CommunityToolkit.Mvvm を使った MVVM の初期構成を用意しています。
メール受信機能はまだ実装していません。
現在の SHA-256 Git リポジトリと SourceLink GitHub タスクの互換性のため、SourceLink は無効にしています。

## 実行

```powershell
dotnet run
```

## 構成

- `Models/` — メールやアカウントなどのモデル
- `Views/` — Avalonia の画面
- `ViewModels/` — 画面表示と操作のロジック

## ビルド

```powershell
dotnet build
```
