//
// PaperFormat.cs
//
// Author: Kees van Spelde <sicos2002@hotmail.com>
//
// Copyright (c) 2026 Kees van Spelde. (www.magic-sessions.com)
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NON INFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//
// ReSharper disable UnusedMember.Global
namespace LibreOfficeKit.Enums;

/// <summary>
///     Represents supported paper formats for PDF output.
/// </summary>
public enum PageFormat
{
    /// <summary>
    ///     No explicit paper format is set.
    /// </summary>
    Undefined = 0,

    /// <summary>
    ///     Letter.
    /// </summary>
    Letter = 1,

    /// <summary>
    ///     Legal.
    /// </summary>
    Legal = 2,

    /// <summary>
    ///     Tabloid.
    /// </summary>
    Tabloid = 3,

    /// <summary>
    ///     Ledger.
    /// </summary>
    Ledger = 4,

    /// <summary>
    ///     A0.
    /// </summary>
    A0 = 5,

    /// <summary>
    ///     A1.
    /// </summary>
    A1 = 6,

    /// <summary>
    ///     A2.
    /// </summary>
    A2 = 7,

    /// <summary>
    ///     A3.
    /// </summary>
    A3 = 8,

    /// <summary>
    ///     A4.
    /// </summary>
    A4 = 9,

    /// <summary>
    ///     A5.
    /// </summary>
    A5 = 10
}